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

public record EmailDeliveryResult(bool Sent, string Message);

public interface IEmailService
{
    Task<EmailDeliveryResult> SendInvitationAsync(InvitationEmailMessage message, CancellationToken cancellationToken = default);
}
