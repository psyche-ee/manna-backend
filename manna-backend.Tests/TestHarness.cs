using manna_backend.Data;
using manna_backend.Entities;
using manna_backend.Enums;
using manna_backend.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace manna_backend.Tests;

internal sealed class TestHarness : IDisposable
{
    public AppDbContext Db { get; }
    public IProjectAuthorizationService Authorization { get; }
    public IProjectService Projects { get; }
    public IInvitationService Invitations { get; }
    public ITaskService Tasks { get; }
    public IAuthService Auth { get; }
    public FakeEmailService Email { get; }

    public TestHarness()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"manna-tests-{Guid.NewGuid()}")
            .Options;

        Db = new AppDbContext(options);
        Db.Database.EnsureCreated();

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Invitations:ExpiresDays"] = "7",
                ["AccountActivation:ExpiresHours"] = "24",
                ["AccountActivation:ResendCooldownSeconds"] = "0",
                ["PasswordReset:ExpiresHours"] = "1",
                ["PasswordReset:ResendCooldownSeconds"] = "0",
                ["App:FrontendBaseUrl"] = "http://localhost:5173",
                ["Jwt:Key"] = "test-only-signing-key-at-least-32-characters-long",
                ["Jwt:Issuer"] = "ManNa.Api",
                ["Jwt:Audience"] = "ManNa.Client"
            })
            .Build();

        Authorization = new ProjectAuthorizationService(Db);
        Projects = new ProjectService(Db, Authorization);
        Email = new FakeEmailService();
        Auth = new AuthService(Db, configuration, Email, NullLogger<AuthService>.Instance);
        Invitations = new InvitationService(
            Db,
            Authorization,
            Email,
            configuration,
            NullLogger<InvitationService>.Instance);
        Tasks = new TaskService(Db, Authorization);
    }

    public User AddUser(string email, string fullName)
    {
        var user = new User
        {
            Email = email.ToLowerInvariant(),
            FullName = fullName,
            PasswordHash = "test"
        };

        Db.Users.Add(user);
        Db.SaveChanges();
        return user;
    }

    public async Task<ProjectMember> AddMembershipAsync(
        Guid projectId,
        Guid userId,
        ProjectRole role)
    {
        var membership = new ProjectMember
        {
            ProjectId = projectId,
            UserId = userId,
            Role = role,
            JoinedAt = DateTime.UtcNow,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        Db.ProjectMembers.Add(membership);
        await Db.SaveChangesAsync();
        return membership;
    }

    public void Dispose() => Db.Dispose();
}

internal sealed class FakeEmailService : IEmailService
{
    public InvitationEmailMessage? LastMessage { get; private set; }
    public AccountActivationEmailMessage? LastActivationMessage { get; private set; }
    public PasswordResetEmailMessage? LastPasswordResetMessage { get; private set; }
    public PasswordChangedEmailMessage? LastPasswordChangedMessage { get; private set; }
    public int ActivationSendCount { get; private set; }
    public int PasswordResetSendCount { get; private set; }
    public int PasswordChangedSendCount { get; private set; }

    public Task<EmailDeliveryResult> SendInvitationAsync(
        InvitationEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        LastMessage = message;
        return Task.FromResult(new EmailDeliveryResult(true, "Delivered by test double."));
    }

    public Task<EmailDeliveryResult> SendAccountActivationAsync(
        AccountActivationEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        LastActivationMessage = message;
        ActivationSendCount++;
        return Task.FromResult(new EmailDeliveryResult(true, "Delivered by test double."));
    }

    public Task<EmailDeliveryResult> SendPasswordResetAsync(
        PasswordResetEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        LastPasswordResetMessage = message;
        PasswordResetSendCount++;
        return Task.FromResult(new EmailDeliveryResult(true, "Delivered by test double."));
    }

    public Task<EmailDeliveryResult> SendPasswordChangedAsync(
        PasswordChangedEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        LastPasswordChangedMessage = message;
        PasswordChangedSendCount++;
        return Task.FromResult(new EmailDeliveryResult(true, "Delivered by test double."));
    }
}

internal static class InvitationToken
{
    public static string FromLastEmail(FakeEmailService email)
    {
        var link = email.LastMessage?.InvitationLink
            ?? throw new InvalidOperationException("No invitation email has been captured.");

        return ReadToken(link);
    }

    private static string ReadToken(string link)
    {
        var query = new Uri(link).Query.TrimStart('?');
        var tokenPart = query
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .First(part => part.StartsWith("token=", StringComparison.Ordinal));

        return Uri.UnescapeDataString(tokenPart["token=".Length..]);
    }
}

internal static class ActivationToken
{
    public static string FromLastEmail(FakeEmailService email)
    {
        var link = email.LastActivationMessage?.ActivationLink
            ?? throw new InvalidOperationException("No activation email has been captured.");

        var query = new Uri(link).Query.TrimStart('?');
        var tokenPart = query
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .First(part => part.StartsWith("token=", StringComparison.Ordinal));

        return Uri.UnescapeDataString(tokenPart["token=".Length..]);
    }
}

internal static class PasswordResetToken
{
    public static string FromLastEmail(FakeEmailService email)
    {
        var link = email.LastPasswordResetMessage?.ResetLink
            ?? throw new InvalidOperationException("No password reset email has been captured.");

        var query = new Uri(link).Query.TrimStart('?');
        var tokenPart = query
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .First(part => part.StartsWith("token=", StringComparison.Ordinal));

        return Uri.UnescapeDataString(tokenPart["token=".Length..]);
    }
}
