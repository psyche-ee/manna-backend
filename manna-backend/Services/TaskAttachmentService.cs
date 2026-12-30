using manna_backend.Data;
using manna_backend.DTOs;
using manna_backend.Entities;
using manna_backend.Enums;
using manna_backend.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace manna_backend.Services;

public interface ITaskAttachmentService
{
    Task<List<TaskAttachmentDto>> GetAttachmentsAsync(Guid taskId, Guid projectId, Guid userId);
    Task<TaskAttachmentDto> AddAttachmentAsync(Guid taskId, Guid projectId, UploadTaskAttachmentRequest request, Guid userId);
    Task DeleteAttachmentAsync(Guid taskId, Guid attachmentId, Guid projectId, Guid userId);
}

public class TaskAttachmentService : ITaskAttachmentService
{
    private readonly AppDbContext _db;
    private readonly IProjectAuthorizationService _authorization;

    public TaskAttachmentService(AppDbContext db, IProjectAuthorizationService authorization)
    {
        _db = db;
        _authorization = authorization;
    }

    public async Task<List<TaskAttachmentDto>> GetAttachmentsAsync(Guid taskId, Guid projectId, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId && t.ProjectId == projectId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        return await _db.TaskAttachments
            .Where(a => a.TaskItemId == taskId)
            .Include(a => a.UploadedBy)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new TaskAttachmentDto(
                a.Id,
                a.TaskItemId,
                a.UploadedByUserId,
                a.UploadedBy != null ? a.UploadedBy.FullName : string.Empty,
                a.FileName,
                a.ContentType,
                a.FileSizeBytes,
                a.FilePath,
                a.CreatedAt))
            .ToListAsync();
    }

    public async Task<TaskAttachmentDto> AddAttachmentAsync(Guid taskId, Guid projectId, UploadTaskAttachmentRequest request, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId && t.ProjectId == projectId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        if (string.IsNullOrWhiteSpace(request.FileName))
            throw new ValidationFailedException("File name is required.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null)
            throw new UnauthorizedException();

        var attachment = new TaskAttachment
        {
            TaskItemId = taskId,
            UploadedByUserId = userId,
            FileName = request.FileName.Trim(),
            ContentType = request.ContentType ?? "application/octet-stream",
            FilePath = request.FilePath,
            FileSizeBytes = request.FileSizeBytes,
            CreatedAt = DateTime.UtcNow
        };

        _db.TaskAttachments.Add(attachment);
        await _db.SaveChangesAsync();

        return new TaskAttachmentDto(
            attachment.Id,
            attachment.TaskItemId,
            attachment.UploadedByUserId,
            user.FullName,
            attachment.FileName,
            attachment.ContentType,
            attachment.FileSizeBytes,
            attachment.FilePath,
            attachment.CreatedAt);
    }

    public async Task DeleteAttachmentAsync(Guid taskId, Guid attachmentId, Guid projectId, Guid userId)
    {
        await _authorization.RequireMembershipAsync(projectId, userId);

        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId && t.ProjectId == projectId);
        if (task == null)
            throw new NotFoundException("Task not found.");

        var attachment = await _db.TaskAttachments
            .FirstOrDefaultAsync(a => a.Id == attachmentId && a.TaskItemId == taskId);
        if (attachment == null)
            throw new NotFoundException("Attachment not found.");

        _db.TaskAttachments.Remove(attachment);
        await _db.SaveChangesAsync();
    }
}
