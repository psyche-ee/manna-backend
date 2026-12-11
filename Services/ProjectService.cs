using manna_backend.Data;
using manna_backend.DTOs;
using manna_backend.Entities;
using manna_backend.Enums;
using manna_backend.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace manna_backend.Services;

public interface IProjectService
{
    Task<List<ProjectSummaryDto>> GetMyProjectsAsync(Guid userId);
    Task<ProjectSummaryDto> GetProjectAsync(Guid projectId, Guid userId);
    Task<ProjectSummaryDto> CreateProjectAsync(CreateProjectRequest request, Guid userId);
    Task<ProjectSummaryDto> UpdateProjectAsync(Guid projectId, UpdateProjectRequest request, Guid userId);
    Task ArchiveProjectAsync(Guid projectId, Guid userId);
    Task<List<ProjectMemberDto>> GetMembersAsync(Guid projectId, Guid userId);
    Task<ProjectMemberDto> UpdateMemberRoleAsync(Guid projectId, Guid targetUserId, ProjectRole role, Guid userId);
    Task RemoveMemberAsync(Guid projectId, Guid targetUserId, Guid userId);
    Task TransferAdministrationAsync(Guid projectId, TransferAdministrationRequest request, Guid userId);
    Task<List<ProjectActivityDto>> GetActivityAsync(Guid projectId, Guid userId);
}

public class ProjectService : IProjectService
{
    private readonly AppDbContext _db;
    private readonly IProjectAuthorizationService _authorization;

    public ProjectService(AppDbContext db, IProjectAuthorizationService authorization)
    {
        _db = db;
        _authorization = authorization;
    }

    public async Task<List<ProjectSummaryDto>> GetMyProjectsAsync(Guid userId)
    {
        var projects = await _db.ProjectMembers
            .Where(m => m.UserId == userId && m.IsActive && !m.Project.IsArchived)
            .OrderBy(m => m.Project.Name)
            .Select(m => new
            {
                m.Role,
                Project = m.Project,
                MemberCount = m.Project.Members.Count(x => x.IsActive),
                TaskCount = m.Project.Tasks.Count
            })
            .ToListAsync();

        return projects
            .Select(x => ToSummary(x.Project, x.Role, x.MemberCount, x.TaskCount))
            .ToList();
    }

    public async Task<ProjectSummaryDto> GetProjectAsync(Guid projectId, Guid userId)
    {
        var membership = await _authorization.RequireMembershipAsync(projectId, userId);
        var project = await _db.Projects
            .Where(p => p.Id == projectId)
            .Select(p => new
            {
                Project = p,
                MemberCount = p.Members.Count(x => x.IsActive),
                TaskCount = p.Tasks.Count
            })
            .FirstOrDefaultAsync();

        if (project == null)
            throw new NotFoundException("Project not found.");

        return ToSummary(project.Project, membership.Role, project.MemberCount, project.TaskCount);
    }

    public async Task<ProjectSummaryDto> CreateProjectAsync(CreateProjectRequest request, Guid userId)
    {
        var name = ValidateName(request.Name);
        var description = ValidateDescription(request.Description);

        await using var transaction = await _db.BeginTransactionIfSupportedAsync();

        var now = DateTime.UtcNow;
        var project = new Project
        {
            Name = name,
            Description = description,
            CreatedById = userId,
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.Projects.Add(project);

        _db.ProjectMembers.Add(new ProjectMember
        {
            ProjectId = project.Id,
            UserId = userId,
            Role = ProjectRole.Admin,
            JoinedAt = now,
            CreatedAt = now,
            UpdatedAt = now
        });

        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = project.Id,
            UserId = userId,
            Action = "ProjectCreated",
            Details = $"Project '{project.Name}' was created.",
            CreatedAt = now
        });

        await _db.SaveChangesAsync();
        if (transaction != null)
            await transaction.CommitAsync();

        return ToSummary(project, ProjectRole.Admin, 1, 0);
    }

    public async Task<ProjectSummaryDto> UpdateProjectAsync(Guid projectId, UpdateProjectRequest request, Guid userId)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin);

        var project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == projectId);
        if (project == null)
            throw new NotFoundException("Project not found.");

        var name = ValidateName(request.Name);
        var description = ValidateDescription(request.Description);
        var now = DateTime.UtcNow;

        project.Name = name;
        project.Description = description;
        if (request.IsArchived.HasValue)
            project.IsArchived = request.IsArchived.Value;
        project.UpdatedAt = now;

        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = project.Id,
            UserId = userId,
            Action = request.IsArchived == true ? "ProjectArchived" : "ProjectUpdated",
            Details = request.IsArchived == true
                ? $"Project '{project.Name}' was archived."
                : $"Project '{project.Name}' was updated.",
            CreatedAt = now
        });

        await _db.SaveChangesAsync();

        var memberCount = await _db.ProjectMembers.CountAsync(m => m.ProjectId == projectId && m.IsActive);
        var taskCount = await _db.Tasks.CountAsync(t => t.ProjectId == projectId);
        return ToSummary(project, ProjectRole.Admin, memberCount, taskCount);
    }

    public async Task ArchiveProjectAsync(Guid projectId, Guid userId)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin);

        var project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == projectId);
        if (project == null)
            throw new NotFoundException("Project not found.");

        if (project.IsArchived)
            return;

        var now = DateTime.UtcNow;
        project.IsArchived = true;
        project.UpdatedAt = now;

        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = project.Id,
            UserId = userId,
            Action = "ProjectArchived",
            Details = $"Project '{project.Name}' was archived.",
            CreatedAt = now
        });

        await _db.SaveChangesAsync();
    }

    public async Task<List<ProjectMemberDto>> GetMembersAsync(Guid projectId, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var members = await _db.ProjectMembers
            .Include(m => m.User)
            .Where(m => m.ProjectId == projectId && m.IsActive)
            .ToListAsync();

        return members
            .OrderBy(m => m.Role == ProjectRole.Admin ? 0 : m.Role == ProjectRole.Manager ? 1 : 2)
            .ThenBy(m => m.User.FullName)
            .Select(ToMemberDto)
            .ToList();
    }

    public async Task<ProjectMemberDto> UpdateMemberRoleAsync(Guid projectId, Guid targetUserId, ProjectRole role, Guid userId)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin);

        if (role == ProjectRole.Admin)
            throw new ValidationFailedException("Admin cannot be assigned through member role changes. Use administration transfer instead.");

        if (role != ProjectRole.Manager && role != ProjectRole.Member)
            throw new ValidationFailedException("Project role must be Manager or Member.");

        var target = await _db.ProjectMembers
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.ProjectId == projectId && m.UserId == targetUserId && m.IsActive);

        if (target == null)
            throw new NotFoundException("Project member not found.");

        if (target.Role == ProjectRole.Admin)
            throw new ConflictException("The project Admin role can only change through administration transfer.");

        if (target.Role == role)
            return ToMemberDto(target);

        var oldRole = target.Role;
        var now = DateTime.UtcNow;
        target.Role = role;
        target.UpdatedAt = now;

        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = projectId,
            UserId = userId,
            Action = "MemberRoleChanged",
            Details = $"{target.User.FullName}'s role changed from {oldRole} to {role}.",
            CreatedAt = now
        });

        _db.Notifications.Add(new Notification
        {
            ProjectId = projectId,
            UserId = target.UserId,
            Title = "Your project role changed",
            Message = $"You are now a {role} in this project.",
            CreatedAt = now
        });

        await _db.SaveChangesAsync();
        return ToMemberDto(target);
    }

    public async Task RemoveMemberAsync(Guid projectId, Guid targetUserId, Guid userId)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin);

        var target = await _db.ProjectMembers
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.ProjectId == projectId && m.UserId == targetUserId && m.IsActive);

        if (target == null)
            throw new NotFoundException("Project member not found.");

        if (target.Role == ProjectRole.Admin)
        {
            var adminCount = await _db.ProjectMembers
                .CountAsync(m => m.ProjectId == projectId && m.IsActive && m.Role == ProjectRole.Admin);
            if (adminCount <= 1)
                throw new ConflictException("A project must always have at least one Admin. Transfer administration before removing this member.");
        }

        var now = DateTime.UtcNow;
        target.IsActive = false;
        target.RemovedAt = now;
        target.UpdatedAt = now;

        // End any active task assignments for this project so that active
        // assignments always point at active project members. History is
        // retained because assignments are closed rather than deleted.
        var activeAssignments = await _db.TaskAssignments
            .Where(a => a.TaskItem.ProjectId == projectId
                && a.UserId == targetUserId
                && a.EndedAt == null)
            .ToListAsync();

        foreach (var assignment in activeAssignments)
        {
            assignment.EndedAt = now;
            assignment.Status = TaskItemStatus.Cancelled;
            assignment.UpdatedAt = now;
        }

        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = projectId,
            UserId = userId,
            Action = "MemberRemoved",
            Details = activeAssignments.Count == 0
                ? $"{target.User.FullName} was removed from the project."
                : $"{target.User.FullName} was removed from the project and {activeAssignments.Count} active assignment(s) were ended.",
            CreatedAt = now
        });

        await _db.SaveChangesAsync();
    }

    public async Task TransferAdministrationAsync(Guid projectId, TransferAdministrationRequest request, Guid userId)
    {
        var actingMembership = await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin);

        if (request.NewAdminUserId == userId)
            throw new ValidationFailedException("Select another project member as the new Admin.");

        if (request.PreviousAdminRole != ProjectRole.Manager && request.PreviousAdminRole != ProjectRole.Member)
            throw new ValidationFailedException("Your role after transfer must be Manager or Member.");

        var target = await _db.ProjectMembers
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.ProjectId == projectId && m.UserId == request.NewAdminUserId && m.IsActive);

        if (target == null)
            throw new NotFoundException("The selected member is not active in this project.");

        await using var transaction = await _db.BeginTransactionIfSupportedAsync();

        var now = DateTime.UtcNow;
        target.Role = ProjectRole.Admin;
        target.UpdatedAt = now;

        actingMembership.Role = request.PreviousAdminRole;
        actingMembership.UpdatedAt = now;

        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = projectId,
            UserId = userId,
            Action = "AdministrationTransferred",
            Details = $"Administration was transferred to {target.User.FullName}. The previous Admin is now a {request.PreviousAdminRole}.",
            CreatedAt = now
        });

        _db.Notifications.Add(new Notification
        {
            ProjectId = projectId,
            UserId = target.UserId,
            Title = "You are now the project Admin",
            Message = "Project administration was transferred to you.",
            CreatedAt = now
        });

        await _db.SaveChangesAsync();
        if (transaction != null)
            await transaction.CommitAsync();
    }

    public async Task<List<ProjectActivityDto>> GetActivityAsync(Guid projectId, Guid userId)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        return await _db.ActivityLogs
            .Where(a => a.ProjectId == projectId)
            .Include(a => a.User)
            .OrderByDescending(a => a.CreatedAt)
            .Take(100)
            .Select(a => new ProjectActivityDto(
                a.Id,
                a.UserId,
                a.User != null ? a.User.FullName : null,
                a.Action,
                a.Details,
                a.CreatedAt))
            .ToListAsync();
    }

    private static ProjectSummaryDto ToSummary(Project project, ProjectRole role, int memberCount, int taskCount)
    {
        return new ProjectSummaryDto(
            project.Id,
            project.Name,
            project.Description,
            project.CreatedById,
            project.CreatedAt,
            project.UpdatedAt,
            project.IsArchived,
            role,
            memberCount,
            taskCount);
    }

    private static ProjectMemberDto ToMemberDto(ProjectMember member)
    {
        return new ProjectMemberDto(
            member.Id,
            member.UserId,
            member.User.FullName,
            member.User.Email,
            member.Role,
            member.JoinedAt);
    }

    private static string ValidateName(string? name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0)
            throw new ValidationFailedException("Project name is required.");
        if (trimmed.Length > 200)
            throw new ValidationFailedException("Project name cannot exceed 200 characters.");
        return trimmed;
    }

    private static string? ValidateDescription(string? description)
    {
        var trimmed = description?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            return null;
        if (trimmed.Length > 2000)
            throw new ValidationFailedException("Project description cannot exceed 2000 characters.");
        return trimmed;
    }
}
