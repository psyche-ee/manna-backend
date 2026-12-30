using manna_backend.Data;
using manna_backend.DTOs;
using manna_backend.Entities;
using manna_backend.Enums;
using manna_backend.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace manna_backend.Services;

public interface ITaskLabelService
{
    Task<List<TaskLabelDto>> GetLabelsAsync(Guid projectId, Guid userId);
    Task<TaskLabelDto> CreateLabelAsync(Guid projectId, CreateTaskLabelRequest request, Guid userId);
    Task<TaskLabelDto> UpdateLabelAsync(Guid projectId, Guid labelId, UpdateTaskLabelRequest request, Guid userId);
    Task DeleteLabelAsync(Guid projectId, Guid labelId, Guid userId);
    Task<List<TaskLabelDto>> AssignLabelsToTaskAsync(Guid taskId, Guid projectId, List<Guid> labelIds, Guid userId);
    Task RemoveLabelFromTaskAsync(Guid taskId, Guid labelId, Guid projectId, Guid userId);
}

public class TaskLabelService : ITaskLabelService
{
    private readonly AppDbContext _db;
    private readonly IProjectAuthorizationService _authorization;

    public TaskLabelService(AppDbContext db, IProjectAuthorizationService authorization)
    {
        _db = db;
        _authorization = authorization;
    }

    public async Task<List<TaskLabelDto>> GetLabelsAsync(Guid projectId, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);
        return await _db.TaskLabels
            .Where(l => l.ProjectId == projectId)
            .OrderBy(l => l.Name)
            .Select(l => new TaskLabelDto(l.Id, l.ProjectId, l.Name, l.Color, l.CreatedAt))
            .ToListAsync();
    }

    public async Task<TaskLabelDto> CreateLabelAsync(Guid projectId, CreateTaskLabelRequest request, Guid userId)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        var name = (request.Name ?? string.Empty).Trim();
        if (name.Length == 0)
            throw new ValidationFailedException("Label name is required.");
        if (name.Length > 100)
            throw new ValidationFailedException("Label name cannot exceed 100 characters.");

        var color = (request.Color ?? "#6366f1").Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(color, @"^#[0-9A-Fa-f]{6}$"))
            throw new ValidationFailedException("Color must be a valid hex code (e.g. #6366f1).");

        var label = new TaskLabel
        {
            ProjectId = projectId,
            Name = name,
            Color = color,
            CreatedAt = DateTime.UtcNow
        };

        _db.TaskLabels.Add(label);
        await _db.SaveChangesAsync();

        return new TaskLabelDto(label.Id, label.ProjectId, label.Name, label.Color, label.CreatedAt);
    }

    public async Task<TaskLabelDto> UpdateLabelAsync(Guid projectId, Guid labelId, UpdateTaskLabelRequest request, Guid userId)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        var label = await _db.TaskLabels.FirstOrDefaultAsync(l => l.Id == labelId && l.ProjectId == projectId);
        if (label == null)
            throw new NotFoundException("Label not found.");

        var name = (request.Name ?? string.Empty).Trim();
        if (name.Length == 0)
            throw new ValidationFailedException("Label name is required.");
        if (name.Length > 100)
            throw new ValidationFailedException("Label name cannot exceed 100 characters.");

        var color = (request.Color ?? "#6366f1").Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(color, @"^#[0-9A-Fa-f]{6}$"))
            throw new ValidationFailedException("Color must be a valid hex code (e.g. #6366f1).");

        label.Name = name;
        label.Color = color;

        await _db.SaveChangesAsync();
        return new TaskLabelDto(label.Id, label.ProjectId, label.Name, label.Color, label.CreatedAt);
    }

    public async Task DeleteLabelAsync(Guid projectId, Guid labelId, Guid userId)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        var label = await _db.TaskLabels.FirstOrDefaultAsync(l => l.Id == labelId && l.ProjectId == projectId);
        if (label == null)
            throw new NotFoundException("Label not found.");

        _db.TaskLabels.Remove(label);
        await _db.SaveChangesAsync();
    }

    public async Task<List<TaskLabelDto>> AssignLabelsToTaskAsync(Guid taskId, Guid projectId, List<Guid> labelIds, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId && t.ProjectId == projectId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        var requestedIds = (labelIds ?? new List<Guid>()).Distinct().ToList();
        var validLabels = await _db.TaskLabels
            .Where(l => l.ProjectId == projectId && requestedIds.Contains(l.Id))
            .Select(l => l.Id)
            .ToListAsync();

        if (validLabels.Count != requestedIds.Count)
            throw new ValidationFailedException("One or more labels are invalid for this project.");

        var existing = await _db.TaskLabelAssignments
            .Where(la => la.TaskItemId == taskId)
            .Select(la => la.LabelId)
            .ToListAsync();

        var toAdd = validLabels.Where(id => !existing.Contains(id)).ToList();
        foreach (var labelId in toAdd)
        {
            _db.TaskLabelAssignments.Add(new TaskLabelAssignment
            {
                TaskItemId = taskId,
                LabelId = labelId
            });
        }

        await _db.SaveChangesAsync();

        return await _db.TaskLabelAssignments
            .Where(la => la.TaskItemId == taskId)
            .Include(la => la.Label)
            .OrderBy(la => la.Label.Name)
            .Select(la => new TaskLabelDto(
                la.Label.Id,
                la.Label.ProjectId,
                la.Label.Name,
                la.Label.Color,
                la.Label.CreatedAt))
            .ToListAsync();
    }

    public async Task RemoveLabelFromTaskAsync(Guid taskId, Guid labelId, Guid projectId, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId && t.ProjectId == projectId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        var assignment = await _db.TaskLabelAssignments
            .FirstOrDefaultAsync(la => la.TaskItemId == taskId && la.LabelId == labelId);
        if (assignment == null)
            throw new NotFoundException("Label is not assigned to this task.");

        _db.TaskLabelAssignments.Remove(assignment);
        await _db.SaveChangesAsync();
    }
}
