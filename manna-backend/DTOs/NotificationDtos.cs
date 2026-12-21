namespace manna_backend.DTOs;

public record NotificationDto(
    Guid Id,
    Guid? ProjectId,
    string? ProjectName,
    string Title,
    string? Message,
    bool IsRead,
    DateTime CreatedAt
);

public record UpdateNotificationRequest(bool IsRead);
