using System.Text;

namespace manna_backend.Services;

/// <summary>
/// Development-safe email delivery. When no email provider is configured, invitation
/// emails are written to a local outbox instead of being reported as delivered.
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

    public async Task<EmailDeliveryResult> SendInvitationAsync(
        InvitationEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        var configuredPath = _configuration["Email:OutboxPath"];
        var outboxPath = string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(_environment.ContentRootPath, "email-outbox")
            : configuredPath;

        if (!Path.IsPathRooted(outboxPath))
            outboxPath = Path.Combine(_environment.ContentRootPath, outboxPath);

        Directory.CreateDirectory(outboxPath);

        var fileName = $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Sanitize(message.ToEmail)}-invitation.txt";
        var filePath = Path.Combine(outboxPath, fileName);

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

        await File.WriteAllTextAsync(filePath, content, cancellationToken);

        _logger.LogInformation(
            "Email delivery is not configured. Invitation for {Email} was written to the development outbox at {Path}.",
            message.ToEmail,
            filePath);

        return new EmailDeliveryResult(
            false,
            $"Email delivery is not configured. The invitation was written to the development outbox: {filePath}");
    }

    private static string Sanitize(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = value.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        return new string(chars);
    }
}
