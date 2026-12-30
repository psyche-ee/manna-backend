using manna_backend.DTOs;
using manna_backend.Enums;

namespace manna_backend.Services;

public interface ITaskService
{
    Task<TaskPageDto> GetProjectTasksAsync(
        Guid projectId,
        Guid userId,
        int page = 1,
        int pageSize = 8,
        TaskItemStatus? status = null,
        string? search = null,
        bool onlyMine = false,
        string? sort = null,
        TaskPriority? priority = null,
        List<Guid>? labelIds = null,
        bool includeArchived = false);

    Task<List<TaskItemDto>> GetMyTasksAsync(Guid userId, int page = 1, int pageSize = 50, bool includeCompleted = false);
    Task<TaskItemDto> GetTaskAsync(Guid taskId, Guid userId);
    Task<TaskItemDto> CreateAsync(Guid projectId, CreateTaskRequest request, Guid userId);
    Task<TaskItemDto> UpdateAsync(Guid taskId, UpdateTaskRequest request, Guid userId);
    Task<TaskItemDto> UpdateStatusAsync(Guid taskId, TaskItemStatus status, Guid userId);
    Task<TaskItemDto> ApproveAsync(Guid taskId, Guid userId);
    Task<TaskItemDto> SubmitForReviewAsync(Guid taskId, Guid userId);
    Task<TaskItemDto> AssignUsersAsync(Guid taskId, List<Guid> userIds, Guid userId);
    Task<TaskItemDto> UpdateAssignmentStatusAsync(Guid taskId, Guid assignmentId, TaskItemStatus status, Guid userId);
    Task<TaskItemDto> ArchiveTaskAsync(Guid taskId, Guid userId);
    Task<TaskItemDto> RestoreTaskAsync(Guid taskId, Guid userId);

    // Subtasks
    Task<List<SubtaskDto>> GetSubtasksAsync(Guid taskId, Guid userId);
    Task<SubtaskDto> CreateSubtaskAsync(Guid taskId, Guid projectId, CreateTaskRequest request, Guid userId);
    Task<SubtaskDto> UpdateSubtaskAsync(Guid subtaskId, UpdateTaskRequest request, Guid userId);
    Task DeleteSubtaskAsync(Guid subtaskId, Guid userId);

    Task<List<TaskCommentDto>> GetCommentsAsync(Guid taskId, Guid userId);
    Task<TaskCommentDto> AddCommentAsync(Guid taskId, CreateTaskCommentRequest request, Guid userId);
    Task<List<TaskStatusHistoryDto>> GetStatusHistoryAsync(Guid taskId, Guid userId);

    // Reporting
    Task<ProjectTaskReportDto> GetProjectTaskReportAsync(Guid projectId, Guid userId);

    // CSV export
    Task<string> ExportTasksCsvAsync(Guid projectId, Guid userId);
}

public record ProjectTaskReportDto(
    int TotalTasks,
    int CompletedTasks,
    int InProgressTasks,
    int OverdueTasks,
    int BlockedTasks,
    double CompletionRate,
    Dictionary<TaskItemStatus, int> TasksByStatus,
    Dictionary<TaskPriority, int> TasksByPriority,
    List<TaskItemDto> RecentlyCompleted,
    List<TaskItemDto> Overdue
);
