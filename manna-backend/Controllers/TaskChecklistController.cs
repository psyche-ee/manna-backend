using manna_backend.DTOs;
using manna_backend.Services;
using Microsoft.AspNetCore.Mvc;

namespace manna_backend.Controllers;

[Route("api/projects/{projectId:guid}/tasks/{taskId:guid}/checklist")]
public class TaskChecklistController : ApiControllerBase
{
    private readonly ITaskChecklistService _checklistService;

    public TaskChecklistController(ITaskChecklistService checklistService)
    {
        _checklistService = checklistService;
    }

    [HttpGet]
    public async Task<ActionResult<List<TaskChecklistItemDto>>> GetChecklistItems(Guid projectId, Guid taskId)
    {
        var items = await _checklistService.GetChecklistItemsAsync(taskId, projectId, CurrentUserId);
        return Ok(items);
    }

    [HttpPost]
    public async Task<ActionResult<TaskChecklistItemDto>> CreateChecklistItem(Guid projectId, Guid taskId, [FromBody] CreateTaskChecklistItemRequest request)
    {
        var item = await _checklistService.CreateChecklistItemAsync(taskId, projectId, request, CurrentUserId);
        return CreatedAtAction(nameof(GetChecklistItems), new { projectId, taskId }, item);
    }

    [HttpPut("{checklistItemId:guid}")]
    public async Task<ActionResult<TaskChecklistItemDto>> UpdateChecklistItem(Guid projectId, Guid taskId, Guid checklistItemId, [FromBody] UpdateTaskChecklistItemRequest request)
    {
        var item = await _checklistService.UpdateChecklistItemAsync(taskId, checklistItemId, projectId, request, CurrentUserId);
        return Ok(item);
    }

    [HttpDelete("{checklistItemId:guid}")]
    public async Task<ActionResult> DeleteChecklistItem(Guid projectId, Guid taskId, Guid checklistItemId)
    {
        await _checklistService.DeleteChecklistItemAsync(taskId, checklistItemId, projectId, CurrentUserId);
        return NoContent();
    }
}
