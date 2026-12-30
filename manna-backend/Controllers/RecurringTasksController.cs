using manna_backend.DTOs;
using manna_backend.Services;
using Microsoft.AspNetCore.Mvc;

namespace manna_backend.Controllers;

[Route("api/projects/{projectId:guid}/recurring-tasks")]
public class RecurringTasksController : ApiControllerBase
{
    private readonly IRecurringTaskService _recurringTaskService;

    public RecurringTasksController(IRecurringTaskService recurringTaskService)
    {
        _recurringTaskService = recurringTaskService;
    }

    [HttpGet]
    public async Task<ActionResult<List<RecurringTaskRuleDto>>> GetRules(Guid projectId)
    {
        var rules = await _recurringTaskService.GetRulesAsync(projectId, CurrentUserId);
        return Ok(rules);
    }

    [HttpPost("tasks/{taskId:guid}")]
    public async Task<ActionResult<RecurringTaskRuleDto>> CreateRule(Guid projectId, Guid taskId, [FromBody] CreateRecurringTaskRuleRequest request)
    {
        var rule = await _recurringTaskService.CreateRuleAsync(projectId, taskId, request, CurrentUserId);
        return CreatedAtAction(nameof(GetRules), new { projectId }, rule);
    }

    [HttpPut("{ruleId:guid}")]
    public async Task<ActionResult<RecurringTaskRuleDto>> UpdateRule(Guid projectId, Guid ruleId, [FromBody] UpdateRecurringTaskRuleRequest request)
    {
        var rule = await _recurringTaskService.UpdateRuleAsync(projectId, ruleId, request, CurrentUserId);
        return Ok(rule);
    }

    [HttpDelete("{ruleId:guid}")]
    public async Task<ActionResult> DeleteRule(Guid projectId, Guid ruleId)
    {
        await _recurringTaskService.DeleteRuleAsync(projectId, ruleId, CurrentUserId);
        return NoContent();
    }
}
