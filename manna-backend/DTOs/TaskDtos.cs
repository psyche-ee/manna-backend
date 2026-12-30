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

public record SubtaskDto(
    Guid Id,
    Guid ProjectId,
    string Title,
    string? Description,
    TaskItemStatus Status,
    TaskPriority Priority,
    DateTime? DueDate,
    int? EstimatedEffort,
    Guid? CreatedByUserId,
    string? CreatedByName,
    DateTime? CompletedAt,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    List<TaskAssignmentDto> Assignments
);

public record TaskLabelDto(
    Guid Id,
    Guid ProjectId,
    string Name,
    string Color,
    DateTime CreatedAt
);

public record TaskChecklistItemDto(
    Guid Id,
    Guid TaskItemId,
    string Title,
    bool IsCompleted,
    int SortOrder,
    DateTime CreatedAt
);

public record TaskDependencyDto(
    Guid Id,
    Guid TaskItemId,
    Guid DependsOnTaskId,
    string DependsOnTaskTitle,
    TaskItemStatus DependsOnTaskStatus,
    DateTime CreatedAt
);

public record TaskWatcherDto(
    Guid Id,
    Guid TaskItemId,
    Guid UserId,
    string FullName,
    string Email,
    DateTime CreatedAt
);

public record TaskAttachmentDto(
    Guid Id,
    Guid TaskItemId,
    Guid UploadedByUserId,
    string UploadedByName,
    string FileName,
    string ContentType,
    long FileSizeBytes,
    string FilePath,
    DateTime CreatedAt
);

public record TaskTemplateDto(
    Guid Id,
    Guid ProjectId,
    Guid CreatedByUserId,
    string CreatedByName,
    string Title,
    string? Description,
    TaskPriority? Priority,
    int? EstimatedEffort,
    DateTime CreatedAt
);

public record RecurringTaskRuleDto(
    Guid Id,
    Guid TaskItemId,
    RecurrenceFrequency Frequency,
    int Interval,
    DateTime? EndsAt,
    int? MaxOccurrences,
    int OccurrencesCreated,
    bool IsActive,
    DateTime CreatedAt
);

public record TaskItemDto(
    Guid Id,
    Guid ProjectId,
    string Title,
    string? Description,
    TaskItemStatus Status,
    TaskPriority Priority,
    int? EstimatedEffort,
    Guid? CreatedByUserId,
    string? CreatedByName,
    DateTime? DueDate,
    DateTime? CompletedAt,
    bool IsArchived,
    DateTime? ArchivedAt,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    Guid? ParentTaskId,
    string? ParentTaskTitle,
    List<SubtaskDto> Subtasks,
    List<TaskAssignmentDto> Assignments,
    List<TaskLabelDto> Labels,
    List<TaskChecklistItemDto> ChecklistItems,
    List<TaskDependencyDto> Dependencies,
    List<TaskDependencyDto> DependedOnBy,
    List<TaskWatcherDto> Watchers,
    List<TaskAttachmentDto> Attachments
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
    TaskPriority? Priority = null,
    int? EstimatedEffort = null,
    List<Guid>? AssigneeIds = null,
    List<Guid>? LabelIds = null,
    List<Guid>? DependsOnTaskIds = null,
    Guid? ParentTaskId = null
);
public record UpdateTaskRequest(string Title, string? Description, DateTime? DueDate, TaskPriority? Priority = null, int? EstimatedEffort = null);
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

// Label DTOs
public record CreateTaskLabelRequest(string Name, string Color);
public record UpdateTaskLabelRequest(string Name, string Color);

// Checklist DTOs
public record CreateTaskChecklistItemRequest(string Title);
public record UpdateTaskChecklistItemRequest(string? Title, bool? IsCompleted, int? SortOrder);

// Dependency DTOs
public record CreateTaskDependencyRequest(Guid DependsOnTaskId);

// Watcher DTOs
public record AddTaskWatcherRequest(Guid UserId);

// Attachment DTOs
public record UploadTaskAttachmentRequest(string FileName, string ContentType, string FilePath, long FileSizeBytes);

// Template DTOs
public record CreateTaskTemplateRequest(string Title, string? Description, TaskPriority? Priority, int? EstimatedEffort);
public record UpdateTaskTemplateRequest(string Title, string? Description, TaskPriority? Priority, int? EstimatedEffort);
public record InstantiateTaskTemplateRequest(Guid TemplateId, string? TitleOverride, DateTime? DueDate, List<Guid>? AssigneeIds);

// Recurring task DTOs
public record CreateRecurringTaskRuleRequest(RecurrenceFrequency Frequency, int Interval, DateTime? EndsAt, int? MaxOccurrences);
public record UpdateRecurringTaskRuleRequest(RecurrenceFrequency? Frequency, int? Interval, DateTime? EndsAt, int? MaxOccurrences, bool? IsActive);
