using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using manna_backend.Data;
using manna_backend.DTOs;
using manna_backend.Entities;
using manna_backend.Enums;
using manna_backend.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace manna_backend.Services;

public interface IInvitationService
{
    Task<InvitationCreatedDto> CreateAsync(Guid projectId, CreateInvitationRequest request, Guid userId);
    Task<List<InvitationDto>> GetForProjectAsync(Guid projectId, Guid userId);
    Task RevokeAsync(Guid projectId, Guid invitationId, Guid userId);
    Task<InvitationPreviewDto> PreviewAsync(string token);
    Task<AcceptedInvitationDto> AcceptAsync(string token, Guid userId);
}

public class InvitationService : IInvitationService
{
    private readonly AppDbContext _db;
    private readonly IProjectAuthorizationService _authorization;
    private readonly IEmailService _emailService;
    private readonly IConfiguration _configuration;
    private readonly ILogger<InvitationService> _logger;

    public InvitationService(
        AppDbContext db,
        IProjectAuthorizationService authorization,
        IEmailService emailService,
        IConfiguration configuration,
        ILogger<InvitationService> logger)
    {
        _db = db;
        _authorization = authorization;
        _emailService = emailService;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<InvitationCreatedDto> CreateAsync(Guid projectId, CreateInvitationRequest request, Guid userId)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin);

        if (request.Role != ProjectRole.Manager && request.Role != ProjectRole.Member)
            throw new ValidationFailedException("Invitations can only assign the Manager or Member role.");

        var email = NormalizeEmail(request.Email);
        var project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == projectId);
        if (project == null)
            throw new NotFoundException("Project not found.");
        if (project.IsArchived)
            throw new ConflictException("This project is archived and cannot receive new invitations.");

        var inviter = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (inviter == null)
            throw new UnauthorizedException();

        var existingMember = await _db.ProjectMembers
            .AnyAsync(m => m.ProjectId == projectId && m.IsActive && m.User.Email == email);
        if (existingMember)
            throw new ConflictException("This user is already an active member of the project.");

        var now = DateTime.UtcNow;

        var expiredInvitations = await _db.ProjectInvitations
            .Where(i => i.ProjectId == projectId && i.Email == email && i.Status == InvitationStatus.Pending && i.ExpiresAt <= now)
            .ToListAsync();

        foreach (var expired in expiredInvitations)
        {
            expired.Status = InvitationStatus.Expired;
            expired.UpdatedAt = now;
        }

        if (expiredInvitations.Count > 0)
            await _db.SaveChangesAsync();

        var hasPending = await _db.ProjectInvitations
            .AnyAsync(i => i.ProjectId == projectId && i.Email == email && i.Status == InvitationStatus.Pending);

        if (hasPending)
            throw new ConflictException("A pending invitation already exists for this email address.");

        var rawToken = GenerateToken();
        var expiresDays = int.TryParse(_configuration["Invitations:ExpiresDays"], out var days) && days > 0 ? days : 7;
        var expiresAt = now.AddDays(expiresDays);

        var invitation = new ProjectInvitation
        {
            ProjectId = projectId,
            InvitedById = userId,
            Email = email,
            Role = request.Role,
            TokenHash = HashToken(rawToken),
            Status = InvitationStatus.Pending,
            ExpiresAt = expiresAt,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.ProjectInvitations.Add(invitation);

        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = projectId,
            UserId = userId,
            Action = "InvitationCreated",
            Details = $"Invitation sent to {email} as {request.Role}.",
            CreatedAt = now
        });

        await _db.SaveChangesAsync();

        var invitationDto = new InvitationDto(
            invitation.Id,
            invitation.ProjectId,
            invitation.Email,
            invitation.Role,
            invitation.Status,
            invitation.ExpiresAt,
            invitation.AcceptedAt,
            invitation.CreatedAt,
            inviter.FullName);

        var frontendBaseUrl = (_configuration["App:FrontendBaseUrl"] ?? "http://localhost:5173").TrimEnd('/');
        var invitationLink = $"{frontendBaseUrl}/invitations/accept?token={Uri.EscapeDataString(rawToken)}";

        EmailDeliveryResult delivery;
        try
        {
            delivery = await _emailService.SendInvitationAsync(new InvitationEmailMessage(
                invitation.Email,
                project.Name,
                invitation.Role,
                inviter.FullName,
                invitationLink,
                invitation.ExpiresAt));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to deliver invitation email for invitation {InvitationId}", invitation.Id);
            delivery = new EmailDeliveryResult(
                false,
                "The invitation was created, but email delivery failed. Retry later or contact the recipient directly.");
        }

        return new InvitationCreatedDto(invitationDto, new EmailDeliveryDto(delivery.Sent, delivery.Message));
    }

    public async Task<List<InvitationDto>> GetForProjectAsync(Guid projectId, Guid userId)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin);

        var now = DateTime.UtcNow;
        var expired = await _db.ProjectInvitations
            .Where(i => i.ProjectId == projectId && i.Status == InvitationStatus.Pending && i.ExpiresAt <= now)
            .ToListAsync();

        foreach (var invitation in expired)
        {
            invitation.Status = InvitationStatus.Expired;
            invitation.UpdatedAt = now;
        }

        if (expired.Count > 0)
            await _db.SaveChangesAsync();

        return await _db.ProjectInvitations
            .Where(i => i.ProjectId == projectId)
            .Include(i => i.InvitedBy)
            .OrderByDescending(i => i.CreatedAt)
            .Select(i => new InvitationDto(
                i.Id,
                i.ProjectId,
                i.Email,
                i.Role,
                i.Status,
                i.ExpiresAt,
                i.AcceptedAt,
                i.CreatedAt,
                i.InvitedBy.FullName))
            .ToListAsync();
    }

    public async Task RevokeAsync(Guid projectId, Guid invitationId, Guid userId)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin);

        var invitation = await _db.ProjectInvitations
            .FirstOrDefaultAsync(i => i.Id == invitationId && i.ProjectId == projectId);

        if (invitation == null)
            throw new NotFoundException("Invitation not found.");

        if (invitation.Status != InvitationStatus.Pending)
            throw new ConflictException($"Only pending invitations can be revoked. This invitation is {invitation.Status}.");

        var now = DateTime.UtcNow;
        if (invitation.ExpiresAt <= now)
        {
            invitation.Status = InvitationStatus.Expired;
            invitation.UpdatedAt = now;
            await _db.SaveChangesAsync();
            throw new ConflictException("This invitation has expired.");
        }

        invitation.Status = InvitationStatus.Revoked;
        invitation.UpdatedAt = now;

        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = projectId,
            UserId = userId,
            Action = "InvitationRevoked",
            Details = $"Invitation for {invitation.Email} was revoked.",
            CreatedAt = now
        });

        await _db.SaveChangesAsync();
    }

    public async Task<InvitationPreviewDto> PreviewAsync(string token)
    {
        var hash = HashToken(NormalizeToken(token));
        var invitation = await _db.ProjectInvitations
            .Include(i => i.Project)
            .Include(i => i.InvitedBy)
            .FirstOrDefaultAsync(i => i.TokenHash == hash);

        if (invitation == null)
            throw new NotFoundException("This invitation link is invalid.");

        var now = DateTime.UtcNow;
        if (invitation.Status == InvitationStatus.Pending && invitation.ExpiresAt <= now)
        {
            invitation.Status = InvitationStatus.Expired;
            invitation.UpdatedAt = now;
            await _db.SaveChangesAsync();
        }

        return new InvitationPreviewDto(
            invitation.ProjectId,
            invitation.Project.Name,
            invitation.InvitedBy.FullName,
            invitation.Email,
            invitation.Role,
            invitation.Status,
            invitation.ExpiresAt,
            invitation.Status == InvitationStatus.Pending && invitation.ExpiresAt > now && !invitation.Project.IsArchived);
    }

    public async Task<AcceptedInvitationDto> AcceptAsync(string token, Guid userId)
    {
        var hash = HashToken(NormalizeToken(token));
        var now = DateTime.UtcNow;

        var invitation = await _db.ProjectInvitations
            .Include(i => i.Project)
            .FirstOrDefaultAsync(i => i.TokenHash == hash);

        if (invitation == null)
            throw new NotFoundException("This invitation link is invalid.");

        if (invitation.Status != InvitationStatus.Pending)
            throw new ConflictException($"This invitation is {invitation.Status} and can no longer be accepted.");

        if (invitation.ExpiresAt <= now)
        {
            invitation.Status = InvitationStatus.Expired;
            invitation.UpdatedAt = now;
            await _db.SaveChangesAsync();
            throw new ConflictException("This invitation has expired.");
        }

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.IsActive);
        if (user == null)
            throw new UnauthorizedException();

        if (!string.Equals(user.Email, invitation.Email, StringComparison.OrdinalIgnoreCase))
            throw new ForbiddenException("The signed-in account email does not match the invitation email.");

        if (invitation.Project.IsArchived)
            throw new ConflictException("This project is archived and cannot accept new members.");

        await using var transaction = await _db.BeginTransactionIfSupportedAsync();

        try
        {
            var existingMembership = await _db.ProjectMembers
                .FirstOrDefaultAsync(m => m.ProjectId == invitation.ProjectId && m.UserId == userId);

            if (existingMembership != null && existingMembership.IsActive)
                throw new ConflictException("You are already a member of this project.");

            if (existingMembership != null)
            {
                existingMembership.Role = invitation.Role;
                existingMembership.IsActive = true;
                existingMembership.RemovedAt = null;
                existingMembership.JoinedAt = now;
                existingMembership.UpdatedAt = now;
            }
            else
            {
                _db.ProjectMembers.Add(new ProjectMember
                {
                    ProjectId = invitation.ProjectId,
                    UserId = userId,
                    Role = invitation.Role,
                    JoinedAt = now,
                    IsActive = true,
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }

            invitation.Status = InvitationStatus.Accepted;
            invitation.AcceptedAt = now;
            invitation.UpdatedAt = now;

            _db.ActivityLogs.Add(new ActivityLog
            {
                ProjectId = invitation.ProjectId,
                UserId = userId,
                Action = "InvitationAccepted",
                Details = $"{user.FullName} joined the project as {invitation.Role}.",
                CreatedAt = now
            });

            _db.Notifications.Add(new Notification
            {
                ProjectId = invitation.ProjectId,
                UserId = userId,
                Title = "Welcome to the project",
                Message = $"You joined {invitation.Project.Name} as {invitation.Role}.",
                CreatedAt = now
            });

            await _db.SaveChangesAsync();
            if (transaction != null)
                await transaction.CommitAsync();

            return new AcceptedInvitationDto(invitation.ProjectId, invitation.Project.Name, invitation.Role);
        }
        catch (DbUpdateException)
        {
            if (transaction != null)
                await transaction.RollbackAsync();
            throw new ConflictException("This invitation could not be accepted. You may already be a member.");
        }
        catch
        {
            if (transaction != null)
                await transaction.RollbackAsync();
            throw;
        }
    }

    private static string NormalizeToken(string? token)
    {
        var trimmed = (token ?? string.Empty).Trim();
        if (trimmed.Length == 0)
            throw new ValidationFailedException("Invitation token is required.");
        return trimmed;
    }

    private static string NormalizeEmail(string? email)
    {
        var trimmed = (email ?? string.Empty).Trim();
        if (trimmed.Length == 0)
            throw new ValidationFailedException("Email address is required.");
        if (trimmed.Length > 320)
            throw new ValidationFailedException("Email address is too long.");

        try
        {
            var address = new MailAddress(trimmed);
            if (!string.Equals(address.Address, trimmed, StringComparison.OrdinalIgnoreCase))
                throw new ValidationFailedException("Enter a valid email address.");
            return address.Address.ToLowerInvariant();
        }
        catch (FormatException)
        {
            throw new ValidationFailedException("Enter a valid email address.");
        }
    }

    private static string GenerateToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    private static string HashToken(string token)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}
