using manna_backend.DTOs;
using manna_backend.Services;
using Microsoft.AspNetCore.Mvc;

namespace manna_backend.Controllers;

[Route("api/projects/{projectId:guid}/templates")]
public class TaskTemplatesController : ApiControllerBase
{
    private readonly ITaskTemplateService _templateService;

    public TaskTemplatesController(ITaskTemplateService templateService)
    {
        _templateService = templateService;
    }

    [HttpGet]
    public async Task<ActionResult<List<TaskTemplateDto>>> GetTemplates(Guid projectId)
    {
        var templates = await _templateService.GetTemplatesAsync(projectId, CurrentUserId);
        return Ok(templates);
    }

    [HttpPost]
    public async Task<ActionResult<TaskTemplateDto>> CreateTemplate(Guid projectId, [FromBody] CreateTaskTemplateRequest request)
    {
        var template = await _templateService.CreateTemplateAsync(projectId, request, CurrentUserId);
        return CreatedAtAction(nameof(GetTemplates), new { projectId }, template);
    }

    [HttpPut("{templateId:guid}")]
    public async Task<ActionResult<TaskTemplateDto>> UpdateTemplate(Guid projectId, Guid templateId, [FromBody] UpdateTaskTemplateRequest request)
    {
        var template = await _templateService.UpdateTemplateAsync(projectId, templateId, request, CurrentUserId);
        return Ok(template);
    }

    [HttpDelete("{templateId:guid}")]
    public async Task<ActionResult> DeleteTemplate(Guid projectId, Guid templateId)
    {
        await _templateService.DeleteTemplateAsync(projectId, templateId, CurrentUserId);
        return NoContent();
    }

    [HttpPost("{templateId:guid}/instantiate")]
    public async Task<ActionResult<TaskItemDto>> InstantiateTemplate(Guid projectId, Guid templateId, [FromBody] InstantiateTaskTemplateRequest request)
    {
        request = request with { TemplateId = templateId };
        var task = await _templateService.InstantiateTemplateAsync(projectId, CurrentUserId, request);
        return Ok(task);
    }
}
