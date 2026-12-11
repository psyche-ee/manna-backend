using manna_backend.Enums;

namespace manna_backend.DTOs;

public record CreateProjectRequest(string Name, string? Description);
public record UpdateProjectRequest(string Name, string? Description, bool? IsArchived);

public record ProjectSummaryDto(
    Guid Id,
    string Name,
    string? Description,
    Guid CreatedById,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    bool IsArchived,
    ProjectRole CurrentUserRole,
    int ActiveMemberCount,
    int TaskCount
);

public record ProjectMemberDto(
    Guid Id,
    Guid UserId,
    string FullName,
    string Email,
    ProjectRole Role,
    DateTime JoinedAt
);

public record UpdateMemberRoleRequest(ProjectRole Role);
public record TransferAdministrationRequest(Guid NewAdminUserId, ProjectRole PreviousAdminRole);

public record ProjectActivityDto(
    Guid Id,
    Guid? UserId,
    string? UserName,
    string Action,
    string? Details,
    DateTime CreatedAt
);
