namespace manna_backend.Entities;

public class TaskLabel
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string Color { get; set; } = "#6366f1";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<TaskLabelAssignment> TaskAssignments { get; set; } = new List<TaskLabelAssignment>();
}
