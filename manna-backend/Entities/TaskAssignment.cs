using manna_backend.Enums;

namespace manna_backend.Entities;

public class TaskAssignment
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid TaskItemId { get; set; }
    public TaskItem TaskItem { get; set; } = null!;

    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public Guid? AssignedById { get; set; }
    public User? AssignedBy { get; set; }

    public string? Responsibility { get; set; }
    public TaskItemStatus Status { get; set; } = TaskItemStatus.Pending;

    public DateTime AssignedAt { get; set; } = DateTime.UtcNow;
    public DateTime? EndedAt { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
