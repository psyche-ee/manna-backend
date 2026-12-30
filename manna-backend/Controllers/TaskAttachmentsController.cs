using manna_backend.DTOs;
using manna_backend.Services;
using Microsoft.AspNetCore.Mvc;

namespace manna_backend.Controllers;

[Route("api/projects/{projectId:guid}/tasks/{taskId:guid}/attachments")]
public class TaskAttachmentsController : ApiControllerBase
{
    private readonly ITaskAttachmentService _attachmentService;

    public TaskAttachmentsController(ITaskAttachmentService attachmentService)
    {
        _attachmentService = attachmentService;
    }

    [HttpGet]
    public async Task<ActionResult<List<TaskAttachmentDto>>> GetAttachments(Guid projectId, Guid taskId)
    {
        var attachments = await _attachmentService.GetAttachmentsAsync(taskId, projectId, CurrentUserId);
        return Ok(attachments);
    }

    [HttpPost]
    public async Task<ActionResult<TaskAttachmentDto>> AddAttachment(Guid projectId, Guid taskId, [FromBody] UploadTaskAttachmentRequest request)
    {
        var attachment = await _attachmentService.AddAttachmentAsync(taskId, projectId, request, CurrentUserId);
        return CreatedAtAction(nameof(GetAttachments), new { projectId, taskId }, attachment);
    }

    [HttpDelete("{attachmentId:guid}")]
    public async Task<ActionResult> DeleteAttachment(Guid projectId, Guid taskId, Guid attachmentId)
    {
        await _attachmentService.DeleteAttachmentAsync(taskId, attachmentId, projectId, CurrentUserId);
        return NoContent();
    }
}
