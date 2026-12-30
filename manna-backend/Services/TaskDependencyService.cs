using manna_backend.Data;
using manna_backend.DTOs;
using manna_backend.Entities;
using manna_backend.Enums;
using manna_backend.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace manna_backend.Services;

public interface ITaskDependencyService
{
    Task<List<TaskDependencyDto>> GetDependenciesAsync(Guid taskId, Guid projectId, Guid userId);
    Task<TaskDependencyDto> CreateDependencyAsync(Guid taskId, Guid projectId, CreateTaskDependencyRequest request, Guid userId);
    Task DeleteDependencyAsync(Guid taskId, Guid dependencyId, Guid projectId, Guid userId);
}

public class TaskDependencyService : ITaskDependencyService
{
    private readonly AppDbContext _db;
    private readonly IProjectAuthorizationService _authorization;

    public TaskDependencyService(AppDbContext db, IProjectAuthorizationService authorization)
    {
        _db = db;
        _authorization = authorization;
    }

    public async Task<List<TaskDependencyDto>> GetDependenciesAsync(Guid taskId, Guid projectId, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId && t.ProjectId == projectId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        var dependencies = await _db.TaskDependencies
            .Where(d => d.TaskItemId == taskId)
            .Include(d => d.DependsOnTask)
            .OrderBy(d => d.CreatedAt)
            .ToListAsync();

        return dependencies.Select(d => new TaskDependencyDto(
            d.Id,
            d.TaskItemId,
            d.DependsOnTaskId,
            d.DependsOnTask != null ? d.DependsOnTask.Title : string.Empty,
            d.DependsOnTask != null ? d.DependsOnTask.Status : TaskItemStatus.Pending,
            d.CreatedAt)).ToList();
    }

    public async Task<TaskDependencyDto> CreateDependencyAsync(Guid taskId, Guid projectId, CreateTaskDependencyRequest request, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId && t.ProjectId == projectId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        var dependsOnTask = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == request.DependsOnTaskId && t.ProjectId == projectId);
        if (dependsOnTask == null)
            throw new NotFoundException("The task being depended on was not found in this project.");

        if (request.DependsOnTaskId == taskId)
            throw new ValidationFailedException("A task cannot depend on itself.");

        // Check for circular dependency: does dependsOnTask (directly or transitively) depend on taskId?
        if (await WouldCreateCycleAsync(taskId, request.DependsOnTaskId))
            throw new ValidationFailedException("This dependency would create a circular reference.");

        var existing = await _db.TaskDependencies
            .FirstOrDefaultAsync(d => d.TaskItemId == taskId && d.DependsOnTaskId == request.DependsOnTaskId);
        if (existing != null)
            throw new ValidationFailedException("This dependency already exists.");

        var dependency = new TaskDependency
        {
            TaskItemId = taskId,
            DependsOnTaskId = request.DependsOnTaskId,
            CreatedAt = DateTime.UtcNow
        };

        _db.TaskDependencies.Add(dependency);
        await _db.SaveChangesAsync();

        return new TaskDependencyDto(
            dependency.Id,
            dependency.TaskItemId,
            dependency.DependsOnTaskId,
            dependsOnTask.Title,
            dependsOnTask.Status,
            dependency.CreatedAt);
    }

    public async Task DeleteDependencyAsync(Guid taskId, Guid dependencyId, Guid projectId, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId && t.ProjectId == projectId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        var dependency = await _db.TaskDependencies
            .FirstOrDefaultAsync(d => d.Id == dependencyId && d.TaskItemId == taskId);
        if (dependency == null)
            throw new NotFoundException("Dependency not found.");

        _db.TaskDependencies.Remove(dependency);
        await _db.SaveChangesAsync();
    }

    internal async Task<bool> WouldCreateCycleAsync(Guid taskId, Guid dependsOnTaskId)
    {
        // BFS from dependsOnTask following its dependencies; if we reach taskId, adding the edge creates a cycle.
        var visited = new HashSet<Guid> { dependsOnTaskId };
        var queue = new Queue<Guid>();
        queue.Enqueue(dependsOnTaskId);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            var deps = await _db.TaskDependencies
                .Where(d => d.TaskItemId == current)
                .Select(d => d.DependsOnTaskId)
                .ToListAsync();

            foreach (var dep in deps)
            {
                if (dep == taskId)
                    return true;
                if (visited.Add(dep))
                    queue.Enqueue(dep);
            }
        }

        return false;
    }
}
