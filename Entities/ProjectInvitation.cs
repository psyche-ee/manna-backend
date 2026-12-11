using manna_backend.Enums;

namespace manna_backend.Entities;

public class ProjectInvitation
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public Guid InvitedById { get; set; }
    public User InvitedBy { get; set; } = null!;

    public string Email { get; set; } = string.Empty;
    public ProjectRole Role { get; set; } = ProjectRole.Member;

    public string TokenHash { get; set; } = string.Empty;
    public InvitationStatus Status { get; set; } = InvitationStatus.Pending;

    public DateTime ExpiresAt { get; set; }
    public DateTime? AcceptedAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
