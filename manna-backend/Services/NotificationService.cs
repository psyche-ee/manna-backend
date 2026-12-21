using manna_backend.Data;
using manna_backend.DTOs;
using manna_backend.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace manna_backend.Services;

public interface INotificationService
{
    Task<List<NotificationDto>> GetMineAsync(Guid userId);
    Task<int> GetUnreadCountAsync(Guid userId);
    Task UpdateReadAsync(Guid notificationId, Guid userId, bool isRead);
}

public class NotificationService : INotificationService
{
    private readonly AppDbContext _db;

    public NotificationService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<NotificationDto>> GetMineAsync(Guid userId)
    {
        return await _db.Notifications
            .Where(n => n.UserId == userId)
            .Include(n => n.Project)
            .OrderByDescending(n => n.CreatedAt)
            .Take(100)
            .Select(n => new NotificationDto(
                n.Id,
                n.ProjectId,
                n.Project != null ? n.Project.Name : null,
                n.Title,
                n.Message,
                n.IsRead,
                n.CreatedAt))
            .ToListAsync();
    }

    public async Task<int> GetUnreadCountAsync(Guid userId)
    {
        return await _db.Notifications.CountAsync(n => n.UserId == userId && !n.IsRead);
    }

    public async Task UpdateReadAsync(Guid notificationId, Guid userId, bool isRead)
    {
        var notification = await _db.Notifications
            .FirstOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId);

        if (notification == null)
            throw new NotFoundException("Notification not found.");

        notification.IsRead = isRead;
        await _db.SaveChangesAsync();
    }
}
