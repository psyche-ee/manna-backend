using manna_backend.Enums;

namespace manna_backend.Entities;

public class RecurringTaskRule
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid TaskItemId { get; set; }
    public TaskItem TaskItem { get; set; } = null!;

    public RecurrenceFrequency Frequency { get; set; }
    public int Interval { get; set; } = 1;
    public DateTime? EndsAt { get; set; }
    public int? MaxOccurrences { get; set; }
    public int OccurrencesCreated { get; set; } = 0;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
