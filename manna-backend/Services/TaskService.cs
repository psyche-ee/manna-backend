using manna_backend.Data;
using manna_backend.DTOs;
using manna_backend.Entities;
using manna_backend.Enums;
using manna_backend.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace manna_backend.Services;

public class TaskService : ITaskService
{
    private readonly AppDbContext _db;
    private readonly IProjectAuthorizationService _authorization;

    public TaskService(AppDbContext db, IProjectAuthorizationService authorization)
    {
        _db = db;
        _authorization = authorization;
    }

    public async Task<TaskPageDto> GetProjectTasksAsync(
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
        bool includeArchived = false)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var query = _db.Tasks
            .AsNoTracking()
            .Where(t => t.ProjectId == projectId && t.ParentTaskId == null);

        if (!includeArchived)
            query = query.Where(t => !t.IsArchived);

        if (status.HasValue)
        {
            if (!Enum.IsDefined(typeof(TaskItemStatus), status.Value))
                throw new ValidationFailedException("Invalid task status.");
            query = query.Where(t => t.Status == status.Value);
        }

        if (priority.HasValue)
        {
            if (!Enum.IsDefined(typeof(TaskPriority), priority.Value))
                throw new ValidationFailedException("Invalid task priority.");
            query = query.Where(t => t.Priority == priority.Value);
        }

        if (onlyMine)
            query = query.Where(t => t.Assignments.Any(a => a.EndedAt == null && a.UserId == userId));

        if (labelIds != null && labelIds.Count > 0)
        {
            query = query.Where(t => t.LabelAssignments.Any(la => labelIds.Contains(la.LabelId)));
        }

        var term = (search ?? string.Empty).Trim().ToLowerInvariant();
        if (term.Length > 0)
        {
            query = query.Where(t =>
                t.Title.ToLower().Contains(term)
                || (t.Description != null && t.Description.ToLower().Contains(term))
                || t.Assignments.Any(a => a.EndedAt == null && a.User.FullName.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync();
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
        page = Math.Min(page, totalPages);

        var ordered = (sort ?? "newest").Trim().ToLowerInvariant() switch
        {
            "due" => query.OrderBy(t => t.DueDate == null).ThenBy(t => t.DueDate).ThenByDescending(t => t.CreatedAt),
            "title" => query.OrderBy(t => t.Title).ThenByDescending(t => t.CreatedAt),
            "priority" => query.OrderBy(t => t.Priority == TaskPriority.Urgent ? 0 : t.Priority == TaskPriority.High ? 1 : t.Priority == TaskPriority.Medium ? 2 : 3).ThenByDescending(t => t.CreatedAt),
            _ => query.OrderByDescending(t => t.CreatedAt)
        };

        var tasks = await ordered
            .Include(t => t.CreatedByUser)
            .Include(t => t.Assignments)
            .ThenInclude(a => a.User)
            .Include(t => t.LabelAssignments)
            .ThenInclude(la => la.Label)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new TaskPageDto(
            tasks.Select(ToDto).ToList(),
            page,
            pageSize,
            totalCount,
            totalPages);
    }

    public async Task<TaskItemDto> GetTaskAsync(Guid taskId, Guid userId)
    {
        var task = await LoadTaskAsync(taskId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        await _authorization.RequireMembershipAsync(task.ProjectId, userId);
        return ToDto(task);
    }

    public async Task<TaskItemDto> CreateAsync(Guid projectId, CreateTaskRequest request, Guid userId)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        var project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == projectId);
        if (project == null)
            throw new NotFoundException("Project not found.");
        if (project.IsArchived)
            throw new ConflictException("Archived projects cannot receive new tasks.");

        var title = ValidateTitle(request.Title);
        var description = ValidateDescription(request.Description);
        var creator = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        var assigneeIds = (request.AssigneeIds ?? new List<Guid>()).Distinct().ToList();
        var assignees = assigneeIds.Count == 0
            ? new List<ProjectMember>()
            : await _db.ProjectMembers
                .Include(m => m.User)
                .Where(m => m.ProjectId == projectId && m.IsActive && assigneeIds.Contains(m.UserId))
                .ToListAsync();

        if (assignees.Count != assigneeIds.Count)
            throw new ValidationFailedException("Every assignee must be an active member of this project.");

        var labelIds = (request.LabelIds ?? new List<Guid>()).Distinct().ToList();
        var labels = labelIds.Count == 0
            ? new List<TaskLabel>()
            : await _db.TaskLabels
                .Where(l => l.ProjectId == projectId && labelIds.Contains(l.Id))
                .ToListAsync();

        if (labels.Count != labelIds.Count)
            throw new ValidationFailedException("One or more labels are invalid for this project.");

        var dependsOnTaskIds = (request.DependsOnTaskIds ?? new List<Guid>()).Distinct().ToList();
        var dependsOnTasks = new List<TaskItem>();
        if (dependsOnTaskIds.Count > 0)
        {
            dependsOnTasks = await _db.Tasks
                .Where(t => t.ProjectId == projectId && dependsOnTaskIds.Contains(t.Id))
                .ToListAsync();
            if (dependsOnTasks.Count != dependsOnTaskIds.Count)
                throw new ValidationFailedException("One or more dependency tasks are invalid.");

            if (dependsOnTasks.Any(t => t.Id == Guid.Empty))
                throw new ValidationFailedException("A task cannot depend on itself.");
        }

        var now = DateTime.UtcNow;

        var task = new TaskItem
        {
            ProjectId = projectId,
            Title = title,
            Description = description,
            DueDate = request.DueDate,
            Status = TaskItemStatus.Pending,
            Priority = request.Priority ?? TaskPriority.Medium,
            EstimatedEffort = request.EstimatedEffort,
            ParentTaskId = request.ParentTaskId,
            CreatedByUserId = userId,
            CreatedByUser = creator,
            CreatedAt = now,
            UpdatedAt = now
        };

        foreach (var assignee in assignees)
        {
            task.Assignments.Add(new TaskAssignment
            {
                TaskItemId = task.Id,
                UserId = assignee.UserId,
                User = assignee.User,
                AssignedById = userId,
                Status = TaskItemStatus.Pending,
                AssignedAt = now,
                UpdatedAt = now
            });
        }

        foreach (var label in labels)
        {
            task.LabelAssignments.Add(new TaskLabelAssignment
            {
                TaskItemId = task.Id,
                LabelId = label.Id
            });
        }

        foreach (var dep in dependsOnTasks)
        {
            task.Dependencies.Add(new TaskDependency
            {
                TaskItemId = task.Id,
                DependsOnTaskId = dep.Id,
                CreatedAt = now
            });
        }

        _db.Tasks.Add(task);
        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = projectId,
            UserId = userId,
            Action = "TaskCreated",
            Details = assignees.Count == 0
                ? $"Task '{task.Title}' was created."
                : $"Task '{task.Title}' was created and assigned to {assignees.Count} member{(assignees.Count == 1 ? string.Empty : "s")}.",
            CreatedAt = now
        });

        await _db.SaveChangesAsync();
        return ToDto(task);
    }

    public async Task<TaskItemDto> UpdateAsync(Guid taskId, UpdateTaskRequest request, Guid userId)
    {
        var task = await LoadTaskAsync(taskId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        await _authorization.RequireRoleAsync(task.ProjectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        task.Title = ValidateTitle(request.Title);
        task.Description = ValidateDescription(request.Description);
        task.DueDate = request.DueDate;
        task.Priority = request.Priority ?? task.Priority;
        if (request.EstimatedEffort.HasValue)
            task.EstimatedEffort = request.EstimatedEffort.Value;
        task.UpdatedAt = DateTime.UtcNow;

        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = task.ProjectId,
            UserId = userId,
            Action = "TaskUpdated",
            Details = $"Task '{task.Title}' was updated.",
            CreatedAt = task.UpdatedAt
        });

        await _db.SaveChangesAsync();
        return ToDto(task);
    }

    public async Task<TaskItemDto> UpdateStatusAsync(Guid taskId, TaskItemStatus status, Guid userId)
    {
        if (!Enum.IsDefined(typeof(TaskItemStatus), status))
            throw new ValidationFailedException("Invalid task status.");

        var task = await LoadTaskAsync(taskId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        await _authorization.RequireRoleAsync(task.ProjectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        if (task.Status == status)
            return ToDto(task);

        if (!TaskStatusRules.CanTransitionTask(task.Status, status))
            throw new ValidationFailedException($"A task cannot move from {task.Status} to {status}.");

        if (status == TaskItemStatus.Completed)
            EnsureActiveAssignmentsCompleted(task);

        var oldStatus = task.Status;
        var now = DateTime.UtcNow;
        task.Status = status;
        task.UpdatedAt = now;
        task.CompletedAt = status == TaskItemStatus.Completed ? now : null;

        _db.TaskStatusHistories.Add(new TaskStatusHistory
        {
            TaskItemId = task.Id,
            OldStatus = oldStatus,
            NewStatus = status,
            ChangedByUserId = userId,
            ChangedAt = now
        });

        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = task.ProjectId,
            UserId = userId,
            Action = "TaskStatusChanged",
            Details = $"Task '{task.Title}' moved from {oldStatus} to {status}.",
            CreatedAt = now
        });

        await _db.SaveChangesAsync();
        return ToDto(task);
    }

    public async Task<TaskItemDto> ApproveAsync(Guid taskId, Guid userId)
    {
        var task = await LoadTaskAsync(taskId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        await _authorization.RequireRoleAsync(task.ProjectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        if (task.Status != TaskItemStatus.ForReview)
            throw new ValidationFailedException("Only tasks that are awaiting review can be approved.");

        var activeAssignments = task.Assignments.Where(a => a.EndedAt == null).ToList();
        if (activeAssignments.Count == 0)
            throw new ValidationFailedException("This task has no active assignments to approve.");

        if (activeAssignments.Any(a => a.Status != TaskItemStatus.ForReview && a.Status != TaskItemStatus.Completed))
            throw new ValidationFailedException("All active assignments must be submitted for review before the task can be approved.");

        var now = DateTime.UtcNow;
        foreach (var assignment in activeAssignments.Where(a => a.Status == TaskItemStatus.ForReview))
        {
            assignment.Status = TaskItemStatus.Completed;
            assignment.UpdatedAt = now;
        }

        task.Status = TaskItemStatus.Completed;
        task.CompletedAt = now;
        task.UpdatedAt = now;

        _db.TaskStatusHistories.Add(new TaskStatusHistory
        {
            TaskItemId = task.Id,
            OldStatus = TaskItemStatus.ForReview,
            NewStatus = TaskItemStatus.Completed,
            ChangedByUserId = userId,
            ChangedAt = now
        });

        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = task.ProjectId,
            UserId = userId,
            Action = "TaskApproved",
            Details = $"Task '{task.Title}' was approved and completed.",
            CreatedAt = now
        });

        await _db.SaveChangesAsync();
        return ToDto(task);
    }

    public async Task<TaskItemDto> SubmitForReviewAsync(Guid taskId, Guid userId)
    {
        var task = await LoadTaskAsync(taskId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        var membership = await _authorization.RequireMembershipAsync(task.ProjectId, userId);

        if (task.Status == TaskItemStatus.Completed || task.Status == TaskItemStatus.Cancelled)
            throw new ConflictException("This task can no longer be submitted for review.");

        var now = DateTime.UtcNow;
        if (membership.Role == ProjectRole.Member)
        {
            var assignment = task.Assignments
                .FirstOrDefault(a => a.EndedAt == null && a.UserId == userId);

            if (assignment == null)
                throw new ForbiddenException("You can only submit work for your own active assignment.");

            if (!TaskStatusRules.CanTransitionAssignment(assignment.Status, TaskItemStatus.ForReview))
                throw new ValidationFailedException($"Your assignment cannot move from {assignment.Status} to ForReview.");

            assignment.Status = TaskItemStatus.ForReview;
            assignment.UpdatedAt = now;
        }

        // A member's submission only moves the whole task to review once every
        // active assignment has been submitted. Managers and Admins submit the
        // task directly.
        var allAssignmentsSubmitted = task.Assignments
            .Where(a => a.EndedAt == null)
            .All(a => a.Status == TaskItemStatus.ForReview || a.Status == TaskItemStatus.Completed);

        if ((membership.Role != ProjectRole.Member || allAssignmentsSubmitted)
            && task.Status != TaskItemStatus.ForReview
            && TaskStatusRules.CanTransitionTask(task.Status, TaskItemStatus.ForReview))
        {
            var oldStatus = task.Status;
            task.Status = TaskItemStatus.ForReview;
            task.UpdatedAt = now;

            _db.TaskStatusHistories.Add(new TaskStatusHistory
            {
                TaskItemId = task.Id,
                OldStatus = oldStatus,
                NewStatus = TaskItemStatus.ForReview,
                ChangedByUserId = userId,
                ChangedAt = now
            });
        }

        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = task.ProjectId,
            UserId = userId,
            Action = "TaskSubmittedForReview",
            Details = $"Task '{task.Title}' was submitted for review.",
            CreatedAt = now
        });

        await _db.SaveChangesAsync();
        return ToDto(task);
    }

    public async Task<TaskItemDto> AssignUsersAsync(Guid taskId, List<Guid> userIds, Guid userId)
    {
        var task = await LoadTaskAsync(taskId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        await _authorization.RequireRoleAsync(task.ProjectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        var requestedIds = (userIds ?? new List<Guid>()).Distinct().ToList();
        var validIds = await _db.ProjectMembers
            .Where(m => m.ProjectId == task.ProjectId && m.IsActive && requestedIds.Contains(m.UserId))
            .Select(m => m.UserId)
            .ToListAsync();

        if (validIds.Count != requestedIds.Count)
            throw new ValidationFailedException("Every assignee must be an active member of this project.");

        var now = DateTime.UtcNow;
        var activeAssignments = task.Assignments.Where(a => a.EndedAt == null).ToList();

        foreach (var existing in activeAssignments.Where(a => !requestedIds.Contains(a.UserId)))
        {
            existing.EndedAt = now;
            existing.Status = TaskItemStatus.Cancelled;
            existing.UpdatedAt = now;
        }

        var activeUserIds = activeAssignments.Select(a => a.UserId).ToList();
        foreach (var newUserId in requestedIds.Where(id => !activeUserIds.Contains(id)))
        {
            _db.TaskAssignments.Add(new TaskAssignment
            {
                TaskItemId = task.Id,
                UserId = newUserId,
                AssignedById = userId,
                Status = TaskItemStatus.Pending,
                AssignedAt = now,
                UpdatedAt = now
            });
        }

        task.UpdatedAt = now;
        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = task.ProjectId,
            UserId = userId,
            Action = "TaskAssignmentsChanged",
            Details = $"Assignments for task '{task.Title}' were updated.",
            CreatedAt = now
        });

        await _db.SaveChangesAsync();

        await _db.Entry(task).Collection(t => t.Assignments).Query()
            .Include(a => a.User)
            .LoadAsync();

        return ToDto(task);
    }

    public async Task<TaskItemDto> UpdateAssignmentStatusAsync(
        Guid taskId,
        Guid assignmentId,
        TaskItemStatus status,
        Guid userId)
    {
        if (!Enum.IsDefined(typeof(TaskItemStatus), status))
            throw new ValidationFailedException("Invalid assignment status.");

        var task = await LoadTaskAsync(taskId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        var membership = await _authorization.RequireMembershipAsync(task.ProjectId, userId);

        var assignment = task.Assignments.FirstOrDefault(a => a.Id == assignmentId);
        if (assignment == null)
            throw new NotFoundException("Task assignment not found.");

        if (assignment.EndedAt != null)
            throw new ConflictException("This assignment has ended and can no longer be updated.");

        if (membership.Role == ProjectRole.Member)
        {
            if (assignment.UserId != userId)
                throw new ForbiddenException("You can only update your own assignment.");
            if (!TaskStatusRules.IsMemberAssignmentTarget(status))
                throw new ForbiddenException("Members cannot set this assignment status.");
        }

        if (assignment.Status == status)
            return ToDto(task);

        if (!TaskStatusRules.CanTransitionAssignment(assignment.Status, status))
            throw new ValidationFailedException($"An assignment cannot move from {assignment.Status} to {status}.");

        var now = DateTime.UtcNow;
        var oldAssignmentStatus = assignment.Status;
        assignment.Status = status;
        assignment.UpdatedAt = now;

        if (status == TaskItemStatus.InProgress
            && (task.Status == TaskItemStatus.Pending || task.Status == TaskItemStatus.ForReview))
        {
            var oldTaskStatus = task.Status;
            task.Status = TaskItemStatus.InProgress;
            task.CompletedAt = null;
            task.UpdatedAt = now;
            _db.TaskStatusHistories.Add(new TaskStatusHistory
            {
                TaskItemId = task.Id,
                OldStatus = oldTaskStatus,
                NewStatus = TaskItemStatus.InProgress,
                ChangedByUserId = userId,
                ChangedAt = now
            });
        }

        if (status == TaskItemStatus.ForReview
            && (task.Status == TaskItemStatus.Pending || task.Status == TaskItemStatus.InProgress || task.Status == TaskItemStatus.Blocked))
        {
            var activeAssignments = task.Assignments.Where(a => a.EndedAt == null).ToList();
            if (activeAssignments.All(a => a.Status == TaskItemStatus.ForReview || a.Status == TaskItemStatus.Completed))
            {
                var oldTaskStatus = task.Status;
                task.Status = TaskItemStatus.ForReview;
                task.UpdatedAt = now;
                _db.TaskStatusHistories.Add(new TaskStatusHistory
                {
                    TaskItemId = task.Id,
                    OldStatus = oldTaskStatus,
                    NewStatus = TaskItemStatus.ForReview,
                    ChangedByUserId = userId,
                    ChangedAt = now
                });
            }
        }

        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = task.ProjectId,
            UserId = userId,
            Action = "AssignmentStatusChanged",
            Details = $"Assignment for task '{task.Title}' moved from {oldAssignmentStatus} to {status}.",
            CreatedAt = now
        });

        await _db.SaveChangesAsync();
        return ToDto(task);
    }

    public async Task<List<TaskCommentDto>> GetCommentsAsync(Guid taskId, Guid userId)
    {
        var task = await _db.Tasks
            .AsNoTracking()
            .Where(t => t.Id == taskId)
            .Select(t => new { t.Id, t.ProjectId })
            .FirstOrDefaultAsync();

        if (task == null)
            throw new NotFoundException("Task not found.");

        await _authorization.RequireMembershipAsync(task.ProjectId, userId);

        return await _db.TaskComments
            .Where(c => c.TaskItemId == taskId)
            .Include(c => c.User)
            .OrderBy(c => c.CreatedAt)
            .Select(c => new TaskCommentDto(c.Id, c.UserId, c.User.FullName, c.Content, c.CreatedAt))
            .ToListAsync();
    }

    public async Task<TaskCommentDto> AddCommentAsync(Guid taskId, CreateTaskCommentRequest request, Guid userId)
    {
        var content = (request.Content ?? string.Empty).Trim();
        if (content.Length == 0)
            throw new ValidationFailedException("Comment content is required.");
        if (content.Length > 4000)
            throw new ValidationFailedException("Comment content cannot exceed 4000 characters.");

        var task = await _db.Tasks
            .Where(t => t.Id == taskId)
            .Select(t => new { t.Id, t.ProjectId, t.Title })
            .FirstOrDefaultAsync();

        if (task == null)
            throw new NotFoundException("Task not found.");

        await _authorization.RequireMembershipAsync(task.ProjectId, userId);

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null)
            throw new UnauthorizedException();

        var now = DateTime.UtcNow;
        var comment = new TaskComment
        {
            TaskItemId = taskId,
            UserId = userId,
            Content = content,
            CreatedAt = now
        };

        _db.TaskComments.Add(comment);
        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = task.ProjectId,
            UserId = userId,
            Action = "TaskCommentAdded",
            Details = $"{user.FullName} commented on task '{task.Title}'.",
            CreatedAt = now
        });

        await _db.SaveChangesAsync();

        return new TaskCommentDto(comment.Id, userId, user.FullName, comment.Content, comment.CreatedAt);
    }

    public async Task<List<TaskStatusHistoryDto>> GetStatusHistoryAsync(Guid taskId, Guid userId)
    {
        var task = await _db.Tasks
            .AsNoTracking()
            .Where(t => t.Id == taskId)
            .Select(t => new { t.Id, t.ProjectId })
            .FirstOrDefaultAsync();

        if (task == null)
            throw new NotFoundException("Task not found.");

        await _authorization.RequireMembershipAsync(task.ProjectId, userId);

        return await _db.TaskStatusHistories
            .Where(h => h.TaskItemId == taskId)
            .Include(h => h.ChangedByUser)
            .OrderByDescending(h => h.ChangedAt)
            .Select(h => new TaskStatusHistoryDto(
                h.Id,
                h.OldStatus,
                h.NewStatus,
                h.ChangedByUserId,
                h.ChangedByUser != null ? h.ChangedByUser.FullName : null,
                h.ChangedAt))
            .ToListAsync();
    }

    public async Task<List<TaskItemDto>> GetMyTasksAsync(Guid userId, int page = 1, int pageSize = 50, bool includeCompleted = false)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Tasks
            .AsNoTracking()
            .Where(t => !t.IsArchived && t.ParentTaskId == null)
            .Where(t => t.Assignments.Any(a => a.EndedAt == null && a.UserId == userId));

        if (!includeCompleted)
            query = query.Where(t => t.Status != TaskItemStatus.Completed && t.Status != TaskItemStatus.Cancelled);

        var tasks = await query
            .Include(t => t.CreatedByUser)
            .Include(t => t.Assignments)
            .ThenInclude(a => a.User)
            .Include(t => t.LabelAssignments)
            .ThenInclude(la => la.Label)
            .Include(t => t.Project)
            .OrderBy(t => t.DueDate == null)
            .ThenBy(t => t.DueDate)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return tasks.Select(ToDto).ToList();
    }

    public async Task<TaskItemDto> ArchiveTaskAsync(Guid taskId, Guid userId)
    {
        var task = await LoadTaskAsync(taskId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        await _authorization.RequireRoleAsync(task.ProjectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        if (task.IsArchived)
            return ToDto(task);

        var now = DateTime.UtcNow;
        task.IsArchived = true;
        task.ArchivedAt = now;
        task.UpdatedAt = now;

        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = task.ProjectId,
            UserId = userId,
            Action = "TaskArchived",
            Details = $"Task '{task.Title}' was archived.",
            CreatedAt = now
        });

        await _db.SaveChangesAsync();
        return ToDto(task);
    }

    public async Task<TaskItemDto> RestoreTaskAsync(Guid taskId, Guid userId)
    {
        var task = await LoadTaskAsync(taskId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        await _authorization.RequireRoleAsync(task.ProjectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        if (!task.IsArchived)
            return ToDto(task);

        task.IsArchived = false;
        task.ArchivedAt = null;
        task.UpdatedAt = DateTime.UtcNow;

        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = task.ProjectId,
            UserId = userId,
            Action = "TaskRestored",
            Details = $"Task '{task.Title}' was restored.",
            CreatedAt = task.UpdatedAt
        });

        await _db.SaveChangesAsync();
        return ToDto(task);
    }

    // Subtasks

    public async Task<List<SubtaskDto>> GetSubtasksAsync(Guid taskId, Guid userId)
    {
        var task = await LoadTaskAsync(taskId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        await _authorization.RequireMembershipAsync(task.ProjectId, userId);

        return await _db.Tasks
            .Where(t => t.ParentTaskId == taskId)
            .Include(t => t.CreatedByUser)
            .Include(t => t.Assignments)
            .ThenInclude(a => a.User)
            .OrderBy(t => t.CreatedAt)
            .Select(t => new SubtaskDto(
                t.Id,
                t.ProjectId,
                t.Title,
                t.Description,
                t.Status,
                t.Priority,
                t.DueDate,
                t.EstimatedEffort,
                t.CreatedByUserId,
                t.CreatedByUser != null ? t.CreatedByUser.FullName : null,
                t.CompletedAt,
                t.CreatedAt,
                t.UpdatedAt,
                t.Assignments
                    .OrderBy(a => a.AssignedAt)
                    .Select(a => new TaskAssignmentDto(
                        a.Id,
                        a.UserId,
                        a.User != null ? a.User.FullName : string.Empty,
                        a.Responsibility,
                        a.Status,
                        a.AssignedById,
                        a.AssignedAt,
                        a.EndedAt))
                    .ToList()))
            .ToListAsync();
    }

    public async Task<SubtaskDto> CreateSubtaskAsync(Guid taskId, Guid projectId, CreateTaskRequest request, Guid userId)
    {
        var parent = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId && t.ProjectId == projectId);
        if (parent == null)
            throw new NotFoundException("Parent task not found.");

        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        var title = ValidateTitle(request.Title);
        var description = ValidateDescription(request.Description);
        var creator = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId);

        var assigneeIds = (request.AssigneeIds ?? new List<Guid>()).Distinct().ToList();
        var assignees = assigneeIds.Count == 0
            ? new List<ProjectMember>()
            : await _db.ProjectMembers
                .Include(m => m.User)
                .Where(m => m.ProjectId == projectId && m.IsActive && assigneeIds.Contains(m.UserId))
                .ToListAsync();

        if (assignees.Count != assigneeIds.Count)
            throw new ValidationFailedException("Every assignee must be an active member of this project.");

        var now = DateTime.UtcNow;
        var subtask = new TaskItem
        {
            ProjectId = projectId,
            ParentTaskId = taskId,
            Title = title,
            Description = description,
            Status = TaskItemStatus.Pending,
            Priority = request.Priority ?? TaskPriority.Medium,
            EstimatedEffort = request.EstimatedEffort,
            DueDate = request.DueDate,
            CreatedByUserId = userId,
            CreatedByUser = creator,
            CreatedAt = now,
            UpdatedAt = now
        };

        foreach (var assignee in assignees)
        {
            subtask.Assignments.Add(new TaskAssignment
            {
                TaskItemId = subtask.Id,
                UserId = assignee.UserId,
                User = assignee.User,
                AssignedById = userId,
                Status = TaskItemStatus.Pending,
                AssignedAt = now,
                UpdatedAt = now
            });
        }

        _db.Tasks.Add(subtask);
        _db.ActivityLogs.Add(new ActivityLog
        {
            ProjectId = projectId,
            UserId = userId,
            Action = "SubtaskCreated",
            Details = $"Subtask '{subtask.Title}' was created under task '{parent.Title}'.",
            CreatedAt = now
        });

        await _db.SaveChangesAsync();

        var created = await _db.Tasks
            .Include(t => t.CreatedByUser)
            .Include(t => t.Assignments)
            .ThenInclude(a => a.User)
            .FirstAsync(t => t.Id == subtask.Id);

        return new SubtaskDto(
            created.Id,
            created.ProjectId,
            created.Title,
            created.Description,
            created.Status,
            created.Priority,
            created.DueDate,
            created.EstimatedEffort,
            created.CreatedByUserId,
            created.CreatedByUser != null ? created.CreatedByUser.FullName : null,
            created.CompletedAt,
            created.CreatedAt,
            created.UpdatedAt,
            created.Assignments
                .OrderBy(a => a.AssignedAt)
                .Select(a => new TaskAssignmentDto(
                    a.Id,
                    a.UserId,
                    a.User != null ? a.User.FullName : string.Empty,
                    a.Responsibility,
                    a.Status,
                    a.AssignedById,
                    a.AssignedAt,
                    a.EndedAt))
                .ToList());
    }

    public async Task<SubtaskDto> UpdateSubtaskAsync(Guid subtaskId, UpdateTaskRequest request, Guid userId)
    {
        var subtask = await _db.Tasks
            .Include(t => t.CreatedByUser)
            .Include(t => t.Assignments)
            .ThenInclude(a => a.User)
            .FirstOrDefaultAsync(t => t.Id == subtaskId);
        if (subtask == null)
            throw new NotFoundException("Subtask not found.");

        await _authorization.RequireRoleAsync(subtask.ProjectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        subtask.Title = ValidateTitle(request.Title);
        subtask.Description = ValidateDescription(request.Description);
        subtask.DueDate = request.DueDate;
        subtask.Priority = request.Priority ?? subtask.Priority;
        if (request.EstimatedEffort.HasValue)
            subtask.EstimatedEffort = request.EstimatedEffort.Value;
        subtask.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        return new SubtaskDto(
            subtask.Id,
            subtask.ProjectId,
            subtask.Title,
            subtask.Description,
            subtask.Status,
            subtask.Priority,
            subtask.DueDate,
            subtask.EstimatedEffort,
            subtask.CreatedByUserId,
            subtask.CreatedByUser != null ? subtask.CreatedByUser.FullName : null,
            subtask.CompletedAt,
            subtask.CreatedAt,
            subtask.UpdatedAt,
            subtask.Assignments
                .OrderBy(a => a.AssignedAt)
                .Select(a => new TaskAssignmentDto(
                    a.Id,
                    a.UserId,
                    a.User != null ? a.User.FullName : string.Empty,
                    a.Responsibility,
                    a.Status,
                    a.AssignedById,
                    a.AssignedAt,
                    a.EndedAt))
                .ToList());
    }

    public async Task DeleteSubtaskAsync(Guid subtaskId, Guid userId)
    {
        var subtask = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == subtaskId && t.ParentTaskId != null);
        if (subtask == null)
            throw new NotFoundException("Subtask not found.");

        await _authorization.RequireRoleAsync(subtask.ProjectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        _db.Tasks.Remove(subtask);
        await _db.SaveChangesAsync();
    }

    // Reporting

    public async Task<ProjectTaskReportDto> GetProjectTaskReportAsync(Guid projectId, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var tasks = await _db.Tasks
            .Where(t => t.ProjectId == projectId && t.ParentTaskId == null && !t.IsArchived)
            .ToListAsync();

        var now = DateTime.UtcNow;
        var totalTasks = tasks.Count;
        var completedTasks = tasks.Count(t => t.Status == TaskItemStatus.Completed);
        var inProgressTasks = tasks.Count(t => t.Status == TaskItemStatus.InProgress);
        var blockedTasks = tasks.Count(t => t.Status == TaskItemStatus.Blocked);
        var overdueTasks = tasks.Count(t => t.DueDate.HasValue && t.DueDate.Value < now && t.Status != TaskItemStatus.Completed && t.Status != TaskItemStatus.Cancelled);
        var completionRate = totalTasks > 0 ? (double)completedTasks / totalTasks * 100 : 0;

        var tasksByStatus = tasks
            .GroupBy(t => t.Status)
            .ToDictionary(g => g.Key, g => g.Count());

        var tasksByPriority = tasks
            .GroupBy(t => t.Priority)
            .ToDictionary(g => g.Key, g => g.Count());

        var recentlyCompleted = tasks
            .Where(t => t.Status == TaskItemStatus.Completed && t.CompletedAt.HasValue)
            .OrderByDescending(t => t.CompletedAt)
            .Take(5)
            .Select(ToDto)
            .ToList();

        var overdue = tasks
            .Where(t => t.DueDate.HasValue && t.DueDate.Value < now && t.Status != TaskItemStatus.Completed && t.Status != TaskItemStatus.Cancelled)
            .OrderBy(t => t.DueDate)
            .Take(10)
            .Select(ToDto)
            .ToList();

        return new ProjectTaskReportDto(
            totalTasks,
            completedTasks,
            inProgressTasks,
            overdueTasks,
            blockedTasks,
            completionRate,
            tasksByStatus,
            tasksByPriority,
            recentlyCompleted,
            overdue);
    }

    // CSV export

    public async Task<string> ExportTasksCsvAsync(Guid projectId, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var tasks = await _db.Tasks
            .Where(t => t.ProjectId == projectId && t.ParentTaskId == null)
            .Include(t => t.Assignments)
            .ThenInclude(a => a.User)
            .Include(t => t.LabelAssignments)
            .ThenInclude(la => la.Label)
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync();

        var lines = new List<string>
        {
            "Id,Title,Description,Status,Priority,DueDate,CompletedAt,Assignees,Labels,CreatedAt"
        };

        foreach (var task in tasks)
        {
            var assignees = string.Join("; ", task.Assignments
                .Where(a => a.EndedAt == null)
                .Select(a => a.User?.FullName ?? "Unknown"));
            var labels = string.Join("; ", task.LabelAssignments
                .Select(la => la.Label.Name));
            var description = (task.Description ?? string.Empty).Replace("\"", "\"\"");
            if (description.Contains(",") || description.Contains("\"") || description.Contains("\n"))
                description = $"\"{description}\"";

            lines.Add($"{task.Id},\"{task.Title.Replace("\"", "\"\"")}\",{description},{task.Status},{task.Priority},{task.DueDate?.ToString("yyyy-MM-dd") ?? string.Empty},{task.CompletedAt?.ToString("yyyy-MM-ddTHH:mm:ssZ") ?? string.Empty},{assignees},{labels},{task.CreatedAt:yyyy-MM-ddTHH:mm:ssZ}");
        }

        return string.Join("\n", lines);
    }

    private Task<TaskItem?> LoadTaskAsync(Guid taskId)
    {
        return _db.Tasks
            .Include(t => t.CreatedByUser)
            .Include(t => t.Assignments)
            .ThenInclude(a => a.User)
            .FirstOrDefaultAsync(t => t.Id == taskId);
    }

    private static void EnsureActiveAssignmentsCompleted(TaskItem task)
    {
        var activeAssignments = task.Assignments.Where(a => a.EndedAt == null).ToList();
        if (activeAssignments.Count > 0
            && activeAssignments.Any(a => a.Status != TaskItemStatus.Completed))
        {
            throw new ValidationFailedException("All active assignments must be completed before the task can be completed.");
        }
    }

    private static TaskItemDto ToDto(TaskItem task)
    {
        return new TaskItemDto(
            task.Id,
            task.ProjectId,
            task.Title,
            task.Description,
            task.Status,
            task.Priority,
            task.EstimatedEffort,
            task.CreatedByUserId,
            task.CreatedByUser != null ? task.CreatedByUser.FullName : null,
            task.DueDate,
            task.CompletedAt,
            task.IsArchived,
            task.ArchivedAt,
            task.CreatedAt,
            task.UpdatedAt,
            task.ParentTaskId,
            task.ParentTask != null ? task.ParentTask.Title : null,
            task.ChildTasks
                .OrderBy(s => s.CreatedAt)
                .Select(s => new SubtaskDto(
                    s.Id,
                    s.ProjectId,
                    s.Title,
                    s.Description,
                    s.Status,
                    s.Priority,
                    s.DueDate,
                    s.EstimatedEffort,
                    s.CreatedByUserId,
                    s.CreatedByUser != null ? s.CreatedByUser.FullName : null,
                    s.CompletedAt,
                    s.CreatedAt,
                    s.UpdatedAt,
                    s.Assignments
                        .OrderBy(a => a.AssignedAt)
                        .Select(a => new TaskAssignmentDto(
                            a.Id,
                            a.UserId,
                            a.User != null ? a.User.FullName : string.Empty,
                            a.Responsibility,
                            a.Status,
                            a.AssignedById,
                            a.AssignedAt,
                            a.EndedAt))
                        .ToList()))
                .ToList(),
            task.Assignments
                .OrderBy(a => a.AssignedAt)
                .Select(a => new TaskAssignmentDto(
                    a.Id,
                    a.UserId,
                    a.User != null ? a.User.FullName : string.Empty,
                    a.Responsibility,
                    a.Status,
                    a.AssignedById,
                    a.AssignedAt,
                    a.EndedAt))
                .ToList(),
            task.LabelAssignments
                .OrderBy(la => la.Label.Name)
                .Select(la => new TaskLabelDto(
                    la.Label.Id,
                    la.Label.ProjectId,
                    la.Label.Name,
                    la.Label.Color,
                    la.Label.CreatedAt))
                .ToList(),
            task.ChecklistItems
                .OrderBy(c => c.SortOrder)
                .ThenBy(c => c.CreatedAt)
                .Select(c => new TaskChecklistItemDto(
                    c.Id,
                    c.TaskItemId,
                    c.Title,
                    c.IsCompleted,
                    c.SortOrder,
                    c.CreatedAt))
                .ToList(),
            task.Dependencies
                .OrderBy(d => d.CreatedAt)
                .Select(d => new TaskDependencyDto(
                    d.Id,
                    d.TaskItemId,
                    d.DependsOnTaskId,
                    d.DependsOnTask != null ? d.DependsOnTask.Title : string.Empty,
                    d.DependsOnTask != null ? d.DependsOnTask.Status : TaskItemStatus.Pending,
                    d.CreatedAt))
                .ToList(),
            task.DependedOnBy
                .OrderBy(d => d.CreatedAt)
                .Select(d => new TaskDependencyDto(
                    d.Id,
                    d.TaskItemId,
                    d.DependsOnTaskId,
                    d.TaskItem != null ? d.TaskItem.Title : string.Empty,
                    d.TaskItem != null ? d.TaskItem.Status : TaskItemStatus.Pending,
                    d.CreatedAt))
                .ToList(),
            task.Watchers
                .OrderBy(w => w.CreatedAt)
                .Select(w => new TaskWatcherDto(
                    w.Id,
                    w.TaskItemId,
                    w.UserId,
                    w.User != null ? w.User.FullName : string.Empty,
                    w.User != null ? w.User.Email : string.Empty,
                    w.CreatedAt))
                .ToList(),
            task.Attachments
                .OrderByDescending(a => a.CreatedAt)
                .Select(a => new TaskAttachmentDto(
                    a.Id,
                    a.TaskItemId,
                    a.UploadedByUserId,
                    a.UploadedBy != null ? a.UploadedBy.FullName : string.Empty,
                    a.FileName,
                    a.ContentType,
                    a.FileSizeBytes,
                    a.FilePath,
                    a.CreatedAt))
                .ToList());
    }

    private static string ValidateTitle(string? title)
    {
        var trimmed = (title ?? string.Empty).Trim();
        if (trimmed.Length == 0)
            throw new ValidationFailedException("Task title is required.");
        if (trimmed.Length > 300)
            throw new ValidationFailedException("Task title cannot exceed 300 characters.");
        return trimmed;
    }

    private static string? ValidateDescription(string? description)
    {
        var trimmed = description?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            return null;
        if (trimmed.Length > 4000)
            throw new ValidationFailedException("Task description cannot exceed 4000 characters.");
        return trimmed;
    }
}
