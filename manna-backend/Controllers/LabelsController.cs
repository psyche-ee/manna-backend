using manna_backend.DTOs;
using manna_backend.Enums;
using manna_backend.Services;
using Microsoft.AspNetCore.Mvc;

namespace manna_backend.Controllers;

[Route("api/projects/{projectId:guid}/labels")]
public class LabelsController : ApiControllerBase
{
    private readonly ITaskLabelService _labelService;

    public LabelsController(ITaskLabelService labelService)
    {
        _labelService = labelService;
    }

    [HttpGet]
    public async Task<ActionResult<List<TaskLabelDto>>> GetLabels(Guid projectId)
    {
        var labels = await _labelService.GetLabelsAsync(projectId, CurrentUserId);
        return Ok(labels);
    }

    [HttpPost]
    public async Task<ActionResult<TaskLabelDto>> CreateLabel(Guid projectId, [FromBody] CreateTaskLabelRequest request)
    {
        var label = await _labelService.CreateLabelAsync(projectId, request, CurrentUserId);
        return CreatedAtAction(nameof(GetLabels), new { projectId }, label);
    }

    [HttpPut("{labelId:guid}")]
    public async Task<ActionResult<TaskLabelDto>> UpdateLabel(Guid projectId, Guid labelId, [FromBody] UpdateTaskLabelRequest request)
    {
        var label = await _labelService.UpdateLabelAsync(projectId, labelId, request, CurrentUserId);
        return Ok(label);
    }

    [HttpDelete("{labelId:guid}")]
    public async Task<ActionResult> DeleteLabel(Guid projectId, Guid labelId)
    {
        await _labelService.DeleteLabelAsync(projectId, labelId, CurrentUserId);
        return NoContent();
    }

    [HttpPost("tasks/{taskId:guid}/assign")]
    public async Task<ActionResult<List<TaskLabelDto>>> AssignLabelsToTask(Guid projectId, Guid taskId, [FromBody] List<Guid> labelIds)
    {
        var labels = await _labelService.AssignLabelsToTaskAsync(taskId, projectId, labelIds ?? new List<Guid>(), CurrentUserId);
        return Ok(labels);
    }

    [HttpDelete("tasks/{taskId:guid}/labels/{labelId:guid}")]
    public async Task<ActionResult> RemoveLabelFromTask(Guid projectId, Guid taskId, Guid labelId)
    {
        await _labelService.RemoveLabelFromTaskAsync(taskId, labelId, projectId, CurrentUserId);
        return NoContent();
    }
}
