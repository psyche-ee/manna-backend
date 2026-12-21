using System.Text;

namespace manna_backend.Services;

/// <summary>
/// Development-safe email delivery. When no email provider is configured, messages are
/// written to a local outbox instead of being reported as delivered.
/// </summary>
public class DevelopmentFileEmailService : IEmailService
{
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<DevelopmentFileEmailService> _logger;

    public DevelopmentFileEmailService(
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger<DevelopmentFileEmailService> logger)
    {
        _configuration = configuration;
        _environment = environment;
        _logger = logger;
    }

    public Task<EmailDeliveryResult> SendInvitationAsync(
        InvitationEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        var content = new StringBuilder()
            .AppendLine("ManNa project invitation")
            .AppendLine("-------------------------")
            .AppendLine($"To: {message.ToEmail}")
            .AppendLine($"Project: {message.ProjectName}")
            .AppendLine($"Role: {message.Role}")
            .AppendLine($"Invited by: {message.InviterName}")
            .AppendLine($"Expires at (UTC): {message.ExpiresAt:O}")
            .AppendLine()
            .AppendLine("Open this link to accept the invitation:")
            .AppendLine(message.InvitationLink)
            .ToString();

        return WriteToOutboxAsync(
            message.ToEmail,
            "invitation",
            "The invitation email",
            content,
            cancellationToken);
    }

    public Task<EmailDeliveryResult> SendAccountActivationAsync(
        AccountActivationEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        var content = new StringBuilder()
            .AppendLine("ManNa account activation")
            .AppendLine("-----------------------")
            .AppendLine($"To: {message.ToEmail}")
            .AppendLine($"Name: {message.FullName}")
            .AppendLine($"Expires at (UTC): {message.ExpiresAt:O}")
            .AppendLine()
            .AppendLine("Open this link to activate the account:")
            .AppendLine(message.ActivationLink)
            .ToString();

        return WriteToOutboxAsync(
            message.ToEmail,
            "activation",
            "The activation email",
            content,
            cancellationToken);
    }

    public Task<EmailDeliveryResult> SendPasswordResetAsync(
        PasswordResetEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        var content = new StringBuilder()
            .AppendLine("ManNa password reset")
            .AppendLine("--------------------")
            .AppendLine($"To: {message.ToEmail}")
            .AppendLine($"Name: {message.FullName}")
            .AppendLine($"Expires at (UTC): {message.ExpiresAt:O}")
            .AppendLine()
            .AppendLine("Open this link to choose a new password:")
            .AppendLine(message.ResetLink)
            .ToString();

        return WriteToOutboxAsync(
            message.ToEmail,
            "password-reset",
            "The password reset email",
            content,
            cancellationToken);
    }

    public Task<EmailDeliveryResult> SendPasswordChangedAsync(
        PasswordChangedEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        var content = new StringBuilder()
            .AppendLine("ManNa password changed")
            .AppendLine("----------------------")
            .AppendLine($"To: {message.ToEmail}")
            .AppendLine($"Name: {message.FullName}")
            .AppendLine($"Changed at (UTC): {message.ChangedAt:O}")
            .AppendLine()
            .AppendLine("If you did not make this change, reset your password here:")
            .AppendLine(message.AccountSecurityUrl)
            .ToString();

        return WriteToOutboxAsync(
            message.ToEmail,
            "password-changed",
            "The password changed email",
            content,
            cancellationToken);
    }

    private async Task<EmailDeliveryResult> WriteToOutboxAsync(
        string toEmail,
        string kind,
        string description,
        string content,
        CancellationToken cancellationToken)
    {
        var configuredPath = _configuration["Email:OutboxPath"];
        var outboxPath = string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(_environment.ContentRootPath, "email-outbox")
            : configuredPath;

        if (!Path.IsPathRooted(outboxPath))
            outboxPath = Path.Combine(_environment.ContentRootPath, outboxPath);

        Directory.CreateDirectory(outboxPath);

        var fileName = $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Sanitize(toEmail)}-{kind}.txt";
        var filePath = Path.Combine(outboxPath, fileName);

        await File.WriteAllTextAsync(filePath, content, cancellationToken);

        _logger.LogInformation(
            "Email delivery is not configured. {Description} for {Email} was written to the development outbox at {Path}.",
            description,
            toEmail,
            filePath);

        return new EmailDeliveryResult(
            false,
            $"Email delivery is not configured. {description} was written to the development outbox: {filePath}");
    }

    private static string Sanitize(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = value.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        return new string(chars);
    }
}
