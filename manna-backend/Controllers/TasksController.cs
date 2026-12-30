using manna_backend.DTOs;
using manna_backend.Enums;
using manna_backend.Services;
using Microsoft.AspNetCore.Mvc;

namespace manna_backend.Controllers;

[Route("api")]
public class TasksController : ApiControllerBase
{
    private readonly ITaskService _taskService;

    public TasksController(ITaskService taskService)
    {
        _taskService = taskService;
    }

    [HttpGet("projects/{projectId:guid}/tasks")]
    public async Task<ActionResult<TaskPageDto>> GetProjectTasks(
        Guid projectId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 8,
        [FromQuery] TaskItemStatus? status = null,
        [FromQuery] string? search = null,
        [FromQuery] bool onlyMine = false,
        [FromQuery] string? sort = null,
        [FromQuery] TaskPriority? priority = null,
        [FromQuery] List<Guid>? labelIds = null,
        [FromQuery] bool includeArchived = false)
    {
        var tasks = await _taskService.GetProjectTasksAsync(
            projectId,
            CurrentUserId,
            page,
            pageSize,
            status,
            search,
            onlyMine,
            sort,
            priority,
            labelIds,
            includeArchived);
        return Ok(tasks);
    }

    [HttpGet("projects/{projectId:guid}/tasks/my")]
    public async Task<ActionResult<List<TaskItemDto>>> GetMyTasks(
        Guid projectId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        [FromQuery] bool includeCompleted = false)
    {
        var tasks = await _taskService.GetMyTasksAsync(CurrentUserId, page, pageSize, includeCompleted);
        return Ok(tasks);
    }

    [HttpGet("projects/{projectId:guid}/tasks/report")]
    public async Task<ActionResult<ProjectTaskReportDto>> GetReport(Guid projectId)
    {
        var report = await _taskService.GetProjectTaskReportAsync(projectId, CurrentUserId);
        return Ok(report);
    }

    [HttpGet("projects/{projectId:guid}/tasks/export")]
    public async Task<ActionResult<string>> ExportCsv(Guid projectId)
    {
        var csv = await _taskService.ExportTasksCsvAsync(projectId, CurrentUserId);
        return Ok(csv);
    }

    [HttpGet("tasks/{id:guid}")]
    public async Task<ActionResult<TaskItemDto>> GetById(Guid id)
    {
        var task = await _taskService.GetTaskAsync(id, CurrentUserId);
        return Ok(task);
    }

    [HttpPost("projects/{projectId:guid}/tasks")]
    public async Task<ActionResult<TaskItemDto>> Create(Guid projectId, [FromBody] CreateTaskRequest request)
    {
        var created = await _taskService.CreateAsync(projectId, request, CurrentUserId);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPut("tasks/{id:guid}")]
    public async Task<ActionResult<TaskItemDto>> Update(Guid id, [FromBody] UpdateTaskRequest request)
    {
        var updated = await _taskService.UpdateAsync(id, request, CurrentUserId);
        return Ok(updated);
    }

    [HttpPut("tasks/{id:guid}/status")]
    public async Task<ActionResult<TaskItemDto>> UpdateStatus(Guid id, [FromBody] UpdateTaskStatusRequest request)
    {
        var updated = await _taskService.UpdateStatusAsync(id, request.Status, CurrentUserId);
        return Ok(updated);
    }

    [HttpPost("tasks/{id:guid}/approve")]
    public async Task<ActionResult<TaskItemDto>> Approve(Guid id)
    {
        var updated = await _taskService.ApproveAsync(id, CurrentUserId);
        return Ok(updated);
    }

    [HttpPost("tasks/{id:guid}/submit-for-review")]
    public async Task<ActionResult<TaskItemDto>> SubmitForReview(Guid id)
    {
        var updated = await _taskService.SubmitForReviewAsync(id, CurrentUserId);
        return Ok(updated);
    }

    [HttpPut("tasks/{id:guid}/assign")]
    public async Task<ActionResult<TaskItemDto>> Assign(Guid id, [FromBody] AssignTaskRequest request)
    {
        var updated = await _taskService.AssignUsersAsync(id, request.UserIds ?? new List<Guid>(), CurrentUserId);
        return Ok(updated);
    }

    [HttpPatch("tasks/{id:guid}/assignments/{assignmentId:guid}/status")]
    public async Task<ActionResult<TaskItemDto>> UpdateAssignmentStatus(
        Guid id,
        Guid assignmentId,
        [FromBody] UpdateAssignmentStatusRequest request)
    {
        var updated = await _taskService.UpdateAssignmentStatusAsync(id, assignmentId, request.Status, CurrentUserId);
        return Ok(updated);
    }

    [HttpPost("tasks/{id:guid}/archive")]
    public async Task<ActionResult<TaskItemDto>> Archive(Guid id)
    {
        var updated = await _taskService.ArchiveTaskAsync(id, CurrentUserId);
        return Ok(updated);
    }

    [HttpPost("tasks/{id:guid}/restore")]
    public async Task<ActionResult<TaskItemDto>> Restore(Guid id)
    {
        var updated = await _taskService.RestoreTaskAsync(id, CurrentUserId);
        return Ok(updated);
    }

    [HttpGet("tasks/{id:guid}/subtasks")]
    public async Task<ActionResult<List<SubtaskDto>>> GetSubtasks(Guid id)
    {
        var subtasks = await _taskService.GetSubtasksAsync(id, CurrentUserId);
        return Ok(subtasks);
    }

    [HttpPost("tasks/{id:guid}/subtasks")]
    public async Task<ActionResult<SubtaskDto>> CreateSubtask(Guid id, [FromBody] CreateTaskRequest request)
    {
        // The projectId comes from the parent task's project; service resolves it.
        var subtask = await _taskService.CreateSubtaskAsync(id, Guid.Empty, request, CurrentUserId);
        return CreatedAtAction(nameof(GetById), new { id = subtask.Id }, subtask);
    }

    [HttpPut("subtasks/{subtaskId:guid}")]
    public async Task<ActionResult<SubtaskDto>> UpdateSubtask(Guid subtaskId, [FromBody] UpdateTaskRequest request)
    {
        var updated = await _taskService.UpdateSubtaskAsync(subtaskId, request, CurrentUserId);
        return Ok(updated);
    }

    [HttpDelete("subtasks/{subtaskId:guid}")]
    public async Task<ActionResult> DeleteSubtask(Guid subtaskId)
    {
        await _taskService.DeleteSubtaskAsync(subtaskId, CurrentUserId);
        return NoContent();
    }

    [HttpGet("tasks/{id:guid}/comments")]
    public async Task<ActionResult<List<TaskCommentDto>>> GetComments(Guid id)
    {
        var comments = await _taskService.GetCommentsAsync(id, CurrentUserId);
        return Ok(comments);
    }

    [HttpPost("tasks/{id:guid}/comments")]
    public async Task<ActionResult<TaskCommentDto>> AddComment(Guid id, [FromBody] CreateTaskCommentRequest request)
    {
        var comment = await _taskService.AddCommentAsync(id, request, CurrentUserId);
        return StatusCode(StatusCodes.Status201Created, comment);
    }

    [HttpGet("tasks/{id:guid}/status-history")]
    public async Task<ActionResult<List<TaskStatusHistoryDto>>> GetStatusHistory(Guid id)
    {
        var history = await _taskService.GetStatusHistoryAsync(id, CurrentUserId);
        return Ok(history);
    }
}
