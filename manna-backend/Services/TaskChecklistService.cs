using manna_backend.Data;
using manna_backend.DTOs;
using manna_backend.Entities;
using manna_backend.Enums;
using manna_backend.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace manna_backend.Services;

public interface ITaskChecklistService
{
    Task<List<TaskChecklistItemDto>> GetChecklistItemsAsync(Guid taskId, Guid projectId, Guid userId);
    Task<TaskChecklistItemDto> CreateChecklistItemAsync(Guid taskId, Guid projectId, CreateTaskChecklistItemRequest request, Guid userId);
    Task<TaskChecklistItemDto> UpdateChecklistItemAsync(Guid taskId, Guid checklistItemId, Guid projectId, UpdateTaskChecklistItemRequest request, Guid userId);
    Task DeleteChecklistItemAsync(Guid taskId, Guid checklistItemId, Guid projectId, Guid userId);
}

public class TaskChecklistService : ITaskChecklistService
{
    private readonly AppDbContext _db;
    private readonly IProjectAuthorizationService _authorization;

    public TaskChecklistService(AppDbContext db, IProjectAuthorizationService authorization)
    {
        _db = db;
        _authorization = authorization;
    }

    public async Task<List<TaskChecklistItemDto>> GetChecklistItemsAsync(Guid taskId, Guid projectId, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId && t.ProjectId == projectId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        return await _db.TaskChecklistItems
            .Where(c => c.TaskItemId == taskId)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.CreatedAt)
            .Select(c => new TaskChecklistItemDto(c.Id, c.TaskItemId, c.Title, c.IsCompleted, c.SortOrder, c.CreatedAt))
            .ToListAsync();
    }

    public async Task<TaskChecklistItemDto> CreateChecklistItemAsync(Guid taskId, Guid projectId, CreateTaskChecklistItemRequest request, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId && t.ProjectId == projectId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        var title = (request.Title ?? string.Empty).Trim();
        if (title.Length == 0)
            throw new ValidationFailedException("Checklist item title is required.");
        if (title.Length > 500)
            throw new ValidationFailedException("Checklist item title cannot exceed 500 characters.");

        var maxSortOrder = await _db.TaskChecklistItems
            .Where(c => c.TaskItemId == taskId)
            .Select(c => (int?)c.SortOrder)
            .MaxAsync() ?? 0;

        var item = new TaskChecklistItem
        {
            TaskItemId = taskId,
            Title = title,
            IsCompleted = false,
            SortOrder = maxSortOrder + 1,
            CreatedAt = DateTime.UtcNow
        };

        _db.TaskChecklistItems.Add(item);
        await _db.SaveChangesAsync();

        return new TaskChecklistItemDto(item.Id, item.TaskItemId, item.Title, item.IsCompleted, item.SortOrder, item.CreatedAt);
    }

    public async Task<TaskChecklistItemDto> UpdateChecklistItemAsync(Guid taskId, Guid checklistItemId, Guid projectId, UpdateTaskChecklistItemRequest request, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId && t.ProjectId == projectId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        var item = await _db.TaskChecklistItems
            .FirstOrDefaultAsync(c => c.Id == checklistItemId && c.TaskItemId == taskId);
        if (item == null)
            throw new NotFoundException("Checklist item not found.");

        if (request.Title != null)
        {
            var title = request.Title.Trim();
            if (title.Length == 0)
                throw new ValidationFailedException("Checklist item title is required.");
            if (title.Length > 500)
                throw new ValidationFailedException("Checklist item title cannot exceed 500 characters.");
            item.Title = title;
        }

        if (request.IsCompleted.HasValue)
            item.IsCompleted = request.IsCompleted.Value;

        if (request.SortOrder.HasValue)
            item.SortOrder = request.SortOrder.Value;

        await _db.SaveChangesAsync();

        return new TaskChecklistItemDto(item.Id, item.TaskItemId, item.Title, item.IsCompleted, item.SortOrder, item.CreatedAt);
    }

    public async Task DeleteChecklistItemAsync(Guid taskId, Guid checklistItemId, Guid projectId, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId && t.ProjectId == projectId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        var item = await _db.TaskChecklistItems
            .FirstOrDefaultAsync(c => c.Id == checklistItemId && c.TaskItemId == taskId);
        if (item == null)
            throw new NotFoundException("Checklist item not found.");

        _db.TaskChecklistItems.Remove(item);
        await _db.SaveChangesAsync();
    }
}
