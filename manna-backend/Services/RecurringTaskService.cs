using manna_backend.Data;
using manna_backend.DTOs;
using manna_backend.Entities;
using manna_backend.Enums;
using manna_backend.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace manna_backend.Services;

public interface IRecurringTaskService
{
    Task<List<RecurringTaskRuleDto>> GetRulesAsync(Guid projectId, Guid userId);
    Task<RecurringTaskRuleDto> CreateRuleAsync(Guid projectId, Guid taskId, CreateRecurringTaskRuleRequest request, Guid userId);
    Task<RecurringTaskRuleDto> UpdateRuleAsync(Guid projectId, Guid ruleId, UpdateRecurringTaskRuleRequest request, Guid userId);
    Task DeleteRuleAsync(Guid projectId, Guid ruleId, Guid userId);
    Task ProcessDueOccurrencesAsync();
}

public class RecurringTaskService : IRecurringTaskService
{
    private readonly AppDbContext _db;
    private readonly ITaskService _taskService;
    private readonly IProjectAuthorizationService _authorization;

    public RecurringTaskService(AppDbContext db, ITaskService taskService, IProjectAuthorizationService authorization)
    {
        _db = db;
        _taskService = taskService;
        _authorization = authorization;
    }

    public async Task<List<RecurringTaskRuleDto>> GetRulesAsync(Guid projectId, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        return await _db.RecurringTaskRules
            .Include(r => r.TaskItem)
            .Where(r => r.TaskItem.ProjectId == projectId)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new RecurringTaskRuleDto(
                r.Id,
                r.TaskItemId,
                r.Frequency,
                r.Interval,
                r.EndsAt,
                r.MaxOccurrences,
                r.OccurrencesCreated,
                r.IsActive,
                r.CreatedAt))
            .ToListAsync();
    }

    public async Task<RecurringTaskRuleDto> CreateRuleAsync(Guid projectId, Guid taskId, CreateRecurringTaskRuleRequest request, Guid userId)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId && t.ProjectId == projectId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        var existing = await _db.RecurringTaskRules.FirstOrDefaultAsync(r => r.TaskItemId == taskId);
        if (existing != null)
            throw new ValidationFailedException("This task already has a recurring rule.");

        if (request.Interval < 1)
            throw new ValidationFailedException("Interval must be at least 1.");

        var rule = new RecurringTaskRule
        {
            TaskItemId = taskId,
            Frequency = request.Frequency,
            Interval = request.Interval,
            EndsAt = request.EndsAt,
            MaxOccurrences = request.MaxOccurrences,
            OccurrencesCreated = 0,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        _db.RecurringTaskRules.Add(rule);
        await _db.SaveChangesAsync();

        return new RecurringTaskRuleDto(
            rule.Id,
            rule.TaskItemId,
            rule.Frequency,
            rule.Interval,
            rule.EndsAt,
            rule.MaxOccurrences,
            rule.OccurrencesCreated,
            rule.IsActive,
            rule.CreatedAt);
    }

    public async Task<RecurringTaskRuleDto> UpdateRuleAsync(Guid projectId, Guid ruleId, UpdateRecurringTaskRuleRequest request, Guid userId)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        var rule = await _db.RecurringTaskRules
            .Include(r => r.TaskItem)
            .FirstOrDefaultAsync(r => r.Id == ruleId && r.TaskItem.ProjectId == projectId);
        if (rule == null)
            throw new NotFoundException("Recurring rule not found.");

        if (request.Frequency.HasValue)
            rule.Frequency = request.Frequency.Value;
        if (request.Interval.HasValue)
        {
            if (request.Interval.Value < 1)
                throw new ValidationFailedException("Interval must be at least 1.");
            rule.Interval = request.Interval.Value;
        }
        if (request.EndsAt.HasValue)
            rule.EndsAt = request.EndsAt.Value;
        if (request.MaxOccurrences.HasValue)
            rule.MaxOccurrences = request.MaxOccurrences.Value;
        if (request.IsActive.HasValue)
            rule.IsActive = request.IsActive.Value;

        await _db.SaveChangesAsync();

        return new RecurringTaskRuleDto(
            rule.Id,
            rule.TaskItemId,
            rule.Frequency,
            rule.Interval,
            rule.EndsAt,
            rule.MaxOccurrences,
            rule.OccurrencesCreated,
            rule.IsActive,
            rule.CreatedAt);
    }

    public async Task DeleteRuleAsync(Guid projectId, Guid ruleId, Guid userId)
    {
        await _authorization.RequireRoleAsync(projectId, userId, ProjectRole.Admin, ProjectRole.Manager);

        var rule = await _db.RecurringTaskRules
            .Include(r => r.TaskItem)
            .FirstOrDefaultAsync(r => r.Id == ruleId && r.TaskItem.ProjectId == projectId);
        if (rule == null)
            throw new NotFoundException("Recurring rule not found.");

        _db.RecurringTaskRules.Remove(rule);
        await _db.SaveChangesAsync();
    }

    public async Task ProcessDueOccurrencesAsync()
    {
        var now = DateTime.UtcNow;

        var rules = await _db.RecurringTaskRules
            .Include(r => r.TaskItem)
            .Where(r => r.IsActive)
            .ToListAsync();

        foreach (var rule in rules)
        {
            if (rule.MaxOccurrences.HasValue && rule.OccurrencesCreated >= rule.MaxOccurrences.Value)
                continue;
            if (rule.EndsAt.HasValue && rule.EndsAt.Value <= now)
                continue;

            var lastOccurrence = await _db.Tasks
                .Where(t => t.ParentTaskId == rule.TaskItemId)
                .OrderByDescending(t => t.CreatedAt)
                .Select(t => t.CreatedAt)
                .FirstOrDefaultAsync();

            DateTime? nextDue = null;
            var baseDate = lastOccurrence == default ? rule.TaskItem.CreatedAt : lastOccurrence;

            switch (rule.Frequency)
            {
                case RecurrenceFrequency.Daily:
                    nextDue = baseDate.AddDays(rule.Interval);
                    break;
                case RecurrenceFrequency.Weekly:
                    nextDue = baseDate.AddDays(rule.Interval * 7);
                    break;
                case RecurrenceFrequency.Monthly:
                    nextDue = baseDate.AddMonths(rule.Interval);
                    break;
            }

            if (!nextDue.HasValue || nextDue.Value > now)
                continue;

            var templateTask = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == rule.TaskItemId);
            if (templateTask == null)
                continue;

            var occurrence = new TaskItem
            {
                ProjectId = templateTask.ProjectId,
                Title = templateTask.Title,
                Description = templateTask.Description,
                Status = TaskItemStatus.Pending,
                Priority = templateTask.Priority,
                EstimatedEffort = templateTask.EstimatedEffort,
                DueDate = nextDue.Value,
                CreatedByUserId = templateTask.CreatedByUserId,
                ParentTaskId = rule.TaskItemId,
                CreatedAt = now,
                UpdatedAt = now
            };

            _db.Tasks.Add(occurrence);
            rule.OccurrencesCreated++;

            _db.ActivityLogs.Add(new ActivityLog
            {
                ProjectId = templateTask.ProjectId,
                UserId = templateTask.CreatedByUserId,
                Action = "RecurringTaskOccurrenceCreated",
                Details = $"Recurring occurrence of task '{templateTask.Title}' created.",
                CreatedAt = now
            });
        }

        await _db.SaveChangesAsync();
    }
}
