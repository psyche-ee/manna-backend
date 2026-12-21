using manna_backend.Enums;

namespace manna_backend.Entities;

public class TaskStatusHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TaskItemId { get; set; }
    public TaskItem TaskItem { get; set; } = null!;

    public TaskItemStatus OldStatus { get; set; }
    public TaskItemStatus NewStatus { get; set; }
    public Guid? ChangedByUserId { get; set; }
    public User? ChangedByUser { get; set; }
    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;
}
