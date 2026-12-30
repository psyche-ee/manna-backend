using manna_backend.Data;
using manna_backend.DTOs;
using manna_backend.Entities;
using manna_backend.Enums;
using manna_backend.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace manna_backend.Services;

public interface ITaskTemplateService
{
    Task<List<TaskTemplateDto>> GetTemplatesAsync(Guid projectId, Guid userId);
    Task<TaskTemplateDto> CreateTemplateAsync(Guid projectId, CreateTaskTemplateRequest request, Guid userId);
    Task<TaskTemplateDto> UpdateTemplateAsync(Guid projectId, Guid templateId, UpdateTaskTemplateRequest request, Guid userId);
    Task DeleteTemplateAsync(Guid projectId, Guid templateId, Guid userId);
    Task<TaskItemDto> InstantiateTemplateAsync(Guid projectId, Guid userId, InstantiateTaskTemplateRequest request);
}

public class TaskTemplateService : ITaskTemplateService
{
    private readonly AppDbContext _db;
    private readonly ITaskService _taskService;
    private readonly IProjectAuthorizationService _authorization;

    public TaskTemplateService(AppDbContext db, ITaskService taskService, IProjectAuthorizationService authorization)
    {
        _db = db;
        _taskService = taskService;
        _authorization = authorization;
    }

    public async Task<List<TaskTemplateDto>> GetTemplatesAsync(Guid projectId, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        return await _db.TaskTemplates
            .Where(t => t.ProjectId == projectId)
            .Include(t => t.CreatedByUser)
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new TaskTemplateDto(
                t.Id,
                t.ProjectId,
                t.CreatedByUserId,
                t.CreatedByUser != null ? t.CreatedByUser.FullName : string.Empty,
                t.Title,
                t.Description,
                t.Priority,
                t.EstimatedEffort,
                t.CreatedAt))
            .ToListAsync();
    }

    public async Task<TaskTemplateDto> CreateTemplateAsync(Guid projectId, CreateTaskTemplateRequest request, Guid userId)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        var title = (request.Title ?? string.Empty).Trim();
        if (title.Length == 0)
            throw new ValidationFailedException("Template title is required.");
        if (title.Length > 300)
            throw new ValidationFailedException("Template title cannot exceed 300 characters.");

        var description = ValidateDescription(request.Description);

        var template = new TaskTemplate
        {
            ProjectId = projectId,
            CreatedByUserId = userId,
            Title = title,
            Description = description,
            Priority = request.Priority,
            EstimatedEffort = request.EstimatedEffort,
            CreatedAt = DateTime.UtcNow
        };

        _db.TaskTemplates.Add(template);
        await _db.SaveChangesAsync();

        return new TaskTemplateDto(
            template.Id,
            template.ProjectId,
            template.CreatedByUserId,
            template.CreatedByUser != null ? template.CreatedByUser.FullName : string.Empty,
            template.Title,
            template.Description,
            template.Priority,
            template.EstimatedEffort,
            template.CreatedAt);
    }

    public async Task<TaskTemplateDto> UpdateTemplateAsync(Guid projectId, Guid templateId, UpdateTaskTemplateRequest request, Guid userId)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        var template = await _db.TaskTemplates.FirstOrDefaultAsync(t => t.Id == templateId && t.ProjectId == projectId);
        if (template == null)
            throw new NotFoundException("Template not found.");

        var title = (request.Title ?? string.Empty).Trim();
        if (title.Length == 0)
            throw new ValidationFailedException("Template title is required.");
        if (title.Length > 300)
            throw new ValidationFailedException("Template title cannot exceed 300 characters.");

        template.Title = title;
        template.Description = ValidateDescription(request.Description);
        template.Priority = request.Priority;
        template.EstimatedEffort = request.EstimatedEffort;

        await _db.SaveChangesAsync();

        return new TaskTemplateDto(
            template.Id,
            template.ProjectId,
            template.CreatedByUserId,
            template.CreatedByUser != null ? template.CreatedByUser.FullName : string.Empty,
            template.Title,
            template.Description,
            template.Priority,
            template.EstimatedEffort,
            template.CreatedAt);
    }

    public async Task DeleteTemplateAsync(Guid projectId, Guid templateId, Guid userId)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        var template = await _db.TaskTemplates.FirstOrDefaultAsync(t => t.Id == templateId && t.ProjectId == projectId);
        if (template == null)
            throw new NotFoundException("Template not found.");

        _db.TaskTemplates.Remove(template);
        await _db.SaveChangesAsync();
    }

    public async Task<TaskItemDto> InstantiateTemplateAsync(Guid projectId, Guid userId, InstantiateTaskTemplateRequest request)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        var template = await _db.TaskTemplates.FirstOrDefaultAsync(t => t.Id == request.TemplateId && t.ProjectId == projectId);
        if (template == null)
            throw new NotFoundException("Template not found.");

        var title = !string.IsNullOrWhiteSpace(request.TitleOverride) ? request.TitleOverride.Trim() : template.Title;
        var description = string.IsNullOrWhiteSpace(request.TitleOverride) ? template.Description : template.Description;

        var created = await _taskService.CreateAsync(projectId, new CreateTaskRequest(
            title,
            description,
            request.DueDate,
            template.Priority,
            template.EstimatedEffort,
            request.AssigneeIds
        ), userId);

        return created;
    }

    private static string? ValidateDescription(string? description)
    {
        var trimmed = description?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            return null;
        if (trimmed.Length > 4000)
            throw new ValidationFailedException("Description cannot exceed 4000 characters.");
        return trimmed;
    }
}
