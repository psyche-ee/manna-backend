using manna_backend.Enums;

namespace manna_backend.DTOs;

public record TaskAssignmentDto(
    Guid Id,
    Guid UserId,
    string FullName,
    string? Responsibility,
    TaskItemStatus Status,
    Guid? AssignedById,
    DateTime AssignedAt,
    DateTime? EndedAt
);

public record TaskItemDto(
    Guid Id,
    Guid ProjectId,
    string Title,
    string? Description,
    TaskItemStatus Status,
    DateTime? DueDate,
    Guid? CreatedByUserId,
    string? CreatedByName,
    DateTime? CompletedAt,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    List<TaskAssignmentDto> Assignments
);

public record TaskPageDto(
    List<TaskItemDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages
);

public record CreateTaskRequest(
    string Title,
    string? Description,
    DateTime? DueDate,
    List<Guid>? AssigneeIds = null
);
public record UpdateTaskRequest(string Title, string? Description, DateTime? DueDate);
public record UpdateTaskStatusRequest(TaskItemStatus Status);
public record AssignTaskRequest(List<Guid> UserIds);
public record UpdateAssignmentStatusRequest(TaskItemStatus Status);

public record CreateTaskCommentRequest(string Content);
public record TaskCommentDto(Guid Id, Guid UserId, string FullName, string Content, DateTime CreatedAt);
public record TaskStatusHistoryDto(
    Guid Id,
    TaskItemStatus OldStatus,
    TaskItemStatus NewStatus,
    Guid? ChangedByUserId,
    string? ChangedByName,
    DateTime ChangedAt
);
