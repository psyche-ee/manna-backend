using manna_backend.Enums;

namespace manna_backend.DTOs;

public record CreateInvitationRequest(string Email, ProjectRole Role);

public record InvitationDto(
    Guid Id,
    Guid ProjectId,
    string Email,
    ProjectRole Role,
    InvitationStatus Status,
    DateTime ExpiresAt,
    DateTime? AcceptedAt,
    DateTime CreatedAt,
    string InvitedByName
);

public record EmailDeliveryDto(bool Sent, string Message);

public record InvitationCreatedDto(InvitationDto Invitation, EmailDeliveryDto EmailDelivery);

public record InvitationPreviewDto(
    Guid ProjectId,
    string ProjectName,
    string InviterName,
    string Email,
    ProjectRole Role,
    InvitationStatus Status,
    DateTime ExpiresAt,
    bool CanAccept
);

public record AcceptInvitationRequest(string Token);

public record AcceptedInvitationDto(Guid ProjectId, string ProjectName, ProjectRole Role);
