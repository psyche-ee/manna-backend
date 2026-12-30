using manna_backend.Data;
using manna_backend.DTOs;
using manna_backend.Entities;
using manna_backend.Enums;
using manna_backend.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace manna_backend.Services;

public interface ITaskWatcherService
{
    Task<List<TaskWatcherDto>> GetWatchersAsync(Guid taskId, Guid projectId, Guid userId);
    Task<TaskWatcherDto> AddWatcherAsync(Guid taskId, Guid projectId, AddTaskWatcherRequest request, Guid userId);
    Task RemoveWatcherAsync(Guid taskId, Guid watcherId, Guid projectId, Guid userId);
    Task<List<Guid>> GetWatcherUserIdsAsync(Guid taskId);
}

public class TaskWatcherService : ITaskWatcherService
{
    private readonly AppDbContext _db;
    private readonly IProjectAuthorizationService _authorization;

    public TaskWatcherService(AppDbContext db, IProjectAuthorizationService authorization)
    {
        _db = db;
        _authorization = authorization;
    }

    public async Task<List<TaskWatcherDto>> GetWatchersAsync(Guid taskId, Guid projectId, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId && t.ProjectId == projectId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        return await _db.TaskWatchers
            .Where(w => w.TaskItemId == taskId)
            .Include(w => w.User)
            .OrderBy(w => w.CreatedAt)
            .Select(w => new TaskWatcherDto(
                w.Id,
                w.TaskItemId,
                w.UserId,
                w.User != null ? w.User.FullName : string.Empty,
                w.User != null ? w.User.Email : string.Empty,
                w.CreatedAt))
            .ToListAsync();
    }

    public async Task<TaskWatcherDto> AddWatcherAsync(Guid taskId, Guid projectId, AddTaskWatcherRequest request, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId && t.ProjectId == projectId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == request.UserId);
        if (user == null)
            throw new NotFoundException("User not found.");

        var isMember = await _db.ProjectMembers
            .AnyAsync(m => m.ProjectId == projectId && m.UserId == request.UserId && m.IsActive);
        if (!isMember)
            throw new ValidationFailedException("Only active project members can watch a task.");

        var existing = await _db.TaskWatchers
            .FirstOrDefaultAsync(w => w.TaskItemId == taskId && w.UserId == request.UserId);
        if (existing != null)
            throw new ValidationFailedException("This user is already watching the task.");

        var watcher = new TaskWatcher
        {
            TaskItemId = taskId,
            UserId = request.UserId,
            CreatedAt = DateTime.UtcNow
        };

        _db.TaskWatchers.Add(watcher);
        await _db.SaveChangesAsync();

        return new TaskWatcherDto(
            watcher.Id,
            watcher.TaskItemId,
            watcher.UserId,
            user.FullName,
            user.Email,
            watcher.CreatedAt);
    }

    public async Task RemoveWatcherAsync(Guid taskId, Guid watcherId, Guid projectId, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId && t.ProjectId == projectId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        var watcher = await _db.TaskWatchers
            .FirstOrDefaultAsync(w => w.Id == watcherId && w.TaskItemId == taskId);
        if (watcher == null)
            throw new NotFoundException("Watcher not found.");

        _db.TaskWatchers.Remove(watcher);
        await _db.SaveChangesAsync();
    }

    public async Task<List<Guid>> GetWatcherUserIdsAsync(Guid taskId)
    {
        return await _db.TaskWatchers
            .Where(w => w.TaskItemId == taskId)
            .Select(w => w.UserId)
            .ToListAsync();
    }
}
