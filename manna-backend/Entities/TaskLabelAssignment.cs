namespace manna_backend.Entities;

public class TaskLabelAssignment
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid TaskItemId { get; set; }
    public TaskItem TaskItem { get; set; } = null!;

    public Guid LabelId { get; set; }
    public TaskLabel Label { get; set; } = null!;
}
