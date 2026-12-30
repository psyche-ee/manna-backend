using manna_backend.Enums;

namespace manna_backend.Entities;

public class TaskTemplate
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public Guid CreatedByUserId { get; set; }
    public User CreatedByUser { get; set; } = null!;

    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public TaskPriority? Priority { get; set; }
    public int? EstimatedEffort { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
