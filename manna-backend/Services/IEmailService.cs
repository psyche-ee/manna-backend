using manna_backend.Enums;

namespace manna_backend.Services;

public record InvitationEmailMessage(
    string ToEmail,
    string ProjectName,
    ProjectRole Role,
    string InviterName,
    string InvitationLink,
    DateTime ExpiresAt
);

public record AccountActivationEmailMessage(
    string ToEmail,
    string FullName,
    string ActivationLink,
    DateTime ExpiresAt
);

public record PasswordResetEmailMessage(
    string ToEmail,
    string FullName,
    string ResetLink,
    DateTime ExpiresAt
);

public record PasswordChangedEmailMessage(
    string ToEmail,
    string FullName,
    DateTime ChangedAt,
    string AccountSecurityUrl
);

public record EmailDeliveryResult(bool Sent, string Message);

public interface IEmailService
{
    Task<EmailDeliveryResult> SendInvitationAsync(
        InvitationEmailMessage message,
        CancellationToken cancellationToken = default);

    Task<EmailDeliveryResult> SendAccountActivationAsync(
        AccountActivationEmailMessage message,
        CancellationToken cancellationToken = default);

    Task<EmailDeliveryResult> SendPasswordResetAsync(
        PasswordResetEmailMessage message,
        CancellationToken cancellationToken = default);

    Task<EmailDeliveryResult> SendPasswordChangedAsync(
        PasswordChangedEmailMessage message,
        CancellationToken cancellationToken = default);
}
