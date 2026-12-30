namespace manna_backend.Entities;

public class TaskDependency
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid TaskItemId { get; set; }
    public TaskItem TaskItem { get; set; } = null!;

    public Guid DependsOnTaskId { get; set; }
    public TaskItem DependsOnTask { get; set; } = null!;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
