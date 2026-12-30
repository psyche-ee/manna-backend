using manna_backend.Entities;
using manna_backend.Enums;
using Microsoft.EntityFrameworkCore;

namespace manna_backend.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();
    public DbSet<ProjectInvitation> ProjectInvitations => Set<ProjectInvitation>();
    public DbSet<TaskItem> Tasks => Set<TaskItem>();
    public DbSet<TaskAssignment> TaskAssignments => Set<TaskAssignment>();
    public DbSet<TaskComment> TaskComments => Set<TaskComment>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();
    public DbSet<TaskStatusHistory> TaskStatusHistories => Set<TaskStatusHistory>();
    public DbSet<TaskLabel> TaskLabels => Set<TaskLabel>();
    public DbSet<TaskLabelAssignment> TaskLabelAssignments => Set<TaskLabelAssignment>();
    public DbSet<TaskChecklistItem> TaskChecklistItems => Set<TaskChecklistItem>();
    public DbSet<TaskDependency> TaskDependencies => Set<TaskDependency>();
    public DbSet<TaskWatcher> TaskWatchers => Set<TaskWatcher>();
    public DbSet<TaskAttachment> TaskAttachments => Set<TaskAttachment>();
    public DbSet<TaskTemplate> TaskTemplates => Set<TaskTemplate>();
    public DbSet<RecurringTaskRule> RecurringTaskRules => Set<RecurringTaskRule>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(u => u.Email).IsUnique();
            entity.Property(u => u.Email).IsRequired().HasMaxLength(320);
            entity.Property(u => u.FullName).IsRequired().HasMaxLength(200);
            entity.Property(u => u.ActivationTokenHash).HasMaxLength(128);
            entity.HasIndex(u => u.ActivationTokenHash).IsUnique();
            entity.Property(u => u.PasswordResetTokenHash).HasMaxLength(128);
            entity.HasIndex(u => u.PasswordResetTokenHash).IsUnique();
        });

        modelBuilder.Entity<Project>(entity =>
        {
            entity.Property(p => p.Name).IsRequired().HasMaxLength(200);
            entity.Property(p => p.Description).HasMaxLength(2000);

            entity.HasOne(p => p.CreatedBy)
                .WithMany(u => u.CreatedProjects)
                .HasForeignKey(p => p.CreatedById)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ProjectMember>(entity =>
        {
            entity.Property(m => m.Role)
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.HasIndex(m => new { m.ProjectId, m.UserId }).IsUnique();
            entity.HasIndex(m => new { m.UserId, m.IsActive });

            entity.HasOne(m => m.Project)
                .WithMany(p => p.Members)
                .HasForeignKey(m => m.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(m => m.User)
                .WithMany(u => u.ProjectMemberships)
                .HasForeignKey(m => m.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.ToTable(t => t.HasCheckConstraint(
                "CK_ProjectMembers_Role",
                "\"Role\" IN ('Admin', 'Manager', 'Member')"));
        });

        modelBuilder.Entity<ProjectInvitation>(entity =>
        {
            entity.Property(i => i.Email).IsRequired().HasMaxLength(320);
            entity.Property(i => i.TokenHash).IsRequired().HasMaxLength(128);
            entity.Property(i => i.Role)
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();
            entity.Property(i => i.Status)
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.HasIndex(i => i.TokenHash).IsUnique();
            entity.HasIndex(i => new { i.ProjectId, i.Email })
                .HasDatabaseName("IX_ProjectInvitations_Pending_Project_Email")
                .HasFilter("\"Status\" = 'Pending'")
                .IsUnique();

            entity.HasOne(i => i.Project)
                .WithMany(p => p.Invitations)
                .HasForeignKey(i => i.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(i => i.InvitedBy)
                .WithMany(u => u.SentInvitations)
                .HasForeignKey(i => i.InvitedById)
                .OnDelete(DeleteBehavior.Restrict);

            entity.ToTable(t =>
            {
                t.HasCheckConstraint(
                    "CK_ProjectInvitations_Role",
                    "\"Role\" IN ('Manager', 'Member')");
                t.HasCheckConstraint(
                    "CK_ProjectInvitations_Status",
                    "\"Status\" IN ('Pending', 'Accepted', 'Declined', 'Expired', 'Revoked')");
            });
        });

        modelBuilder.Entity<TaskItem>(entity =>
        {
            entity.Property(t => t.Title).IsRequired().HasMaxLength(300);
            entity.Property(t => t.Description).HasMaxLength(4000);
            entity.Property(t => t.Status)
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();
            entity.Property(t => t.Priority)
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.HasIndex(t => t.ProjectId);
            entity.HasIndex(t => t.IsArchived);
            entity.HasIndex(t => t.ParentTaskId);

            entity.HasOne(t => t.Project)
                .WithMany(p => p.Tasks)
                .HasForeignKey(t => t.ProjectId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(t => t.CreatedByUser)
                .WithMany()
                .HasForeignKey(t => t.CreatedByUserId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(t => t.ParentTask)
                .WithMany(t => t.ChildTasks)
                .HasForeignKey(t => t.ParentTaskId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.ToTable(t => t.HasCheckConstraint(
                "CK_Tasks_Status",
                "\"Status\" IN ('Pending', 'InProgress', 'ForReview', 'Blocked', 'Completed', 'Cancelled')"));

            entity.ToTable(t => t.HasCheckConstraint(
                "CK_Tasks_Priority",
                "\"Priority\" IN ('Low', 'Medium', 'High', 'Urgent')"));
        });

        modelBuilder.Entity<TaskAssignment>(entity =>
        {
            entity.Property(a => a.Responsibility).HasMaxLength(1000);
            entity.Property(a => a.Status)
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.HasIndex(a => a.TaskItemId);
            entity.HasIndex(a => a.UserId);
            entity.HasIndex(a => new { a.TaskItemId, a.UserId })
                .HasDatabaseName("IX_TaskAssignments_Active_Task_User")
                .HasFilter("\"EndedAt\" IS NULL")
                .IsUnique();

            entity.HasOne(a => a.TaskItem)
                .WithMany(t => t.Assignments)
                .HasForeignKey(a => a.TaskItemId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(a => a.User)
                .WithMany(u => u.TaskAssignments)
                .HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(a => a.AssignedBy)
                .WithMany()
                .HasForeignKey(a => a.AssignedById)
                .OnDelete(DeleteBehavior.SetNull);

            entity.ToTable(t => t.HasCheckConstraint(
                "CK_TaskAssignments_Status",
                "\"Status\" IN ('Pending', 'InProgress', 'ForReview', 'Blocked', 'Completed', 'Cancelled')"));
        });

        modelBuilder.Entity<TaskComment>(entity =>
        {
            entity.Property(c => c.Content).IsRequired().HasMaxLength(4000);

            entity.HasOne(c => c.TaskItem)
                .WithMany(t => t.Comments)
                .HasForeignKey(c => c.TaskItemId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(c => c.User)
                .WithMany(u => u.TaskComments)
                .HasForeignKey(c => c.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TaskStatusHistory>(entity =>
        {
            entity.Property(h => h.OldStatus)
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();
            entity.Property(h => h.NewStatus)
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.HasOne(h => h.TaskItem)
                .WithMany(t => t.StatusHistory)
                .HasForeignKey(h => h.TaskItemId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(h => h.ChangedByUser)
                .WithMany()
                .HasForeignKey(h => h.ChangedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<TaskLabel>(entity =>
        {
            entity.Property(l => l.Name).IsRequired().HasMaxLength(100);
            entity.Property(l => l.Color).IsRequired().HasMaxLength(20);

            entity.HasIndex(l => l.ProjectId);

            entity.HasOne(l => l.Project)
                .WithMany(p => p.Labels)
                .HasForeignKey(l => l.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.ToTable(t => t.HasCheckConstraint(
                "CK_TaskLabels_Color",
                "\"Color\" ~ '^#[0-9A-Fa-f]{6}$'"));
        });

        modelBuilder.Entity<TaskLabelAssignment>(entity =>
        {
            entity.HasIndex(e => new { e.TaskItemId, e.LabelId }).IsUnique();

            entity.HasOne(e => e.TaskItem)
                .WithMany(t => t.LabelAssignments)
                .HasForeignKey(e => e.TaskItemId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Label)
                .WithMany(l => l.TaskAssignments)
                .HasForeignKey(e => e.LabelId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TaskChecklistItem>(entity =>
        {
            entity.Property(c => c.Title).IsRequired().HasMaxLength(500);

            entity.HasIndex(c => c.TaskItemId);

            entity.HasOne(c => c.TaskItem)
                .WithMany(t => t.ChecklistItems)
                .HasForeignKey(c => c.TaskItemId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TaskDependency>(entity =>
        {
            entity.HasIndex(d => d.TaskItemId);
            entity.HasIndex(d => d.DependsOnTaskId);
            entity.HasIndex(d => new { d.TaskItemId, d.DependsOnTaskId }).IsUnique();

            entity.HasOne(d => d.TaskItem)
                .WithMany(t => t.Dependencies)
                .HasForeignKey(d => d.TaskItemId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(d => d.DependsOnTask)
                .WithMany(t => t.DependedOnBy)
                .HasForeignKey(d => d.DependsOnTaskId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.ToTable(t => t.HasCheckConstraint(
                "CK_TaskDependencies_NoSelfDependency",
                "\"TaskItemId\" <> \"DependsOnTaskId\""));
        });

        modelBuilder.Entity<TaskWatcher>(entity =>
        {
            entity.HasIndex(w => new { w.TaskItemId, w.UserId }).IsUnique();
            entity.HasIndex(w => w.UserId);

            entity.HasOne(w => w.TaskItem)
                .WithMany(t => t.Watchers)
                .HasForeignKey(w => w.TaskItemId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(w => w.User)
                .WithMany(u => u.TaskWatchers)
                .HasForeignKey(w => w.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TaskAttachment>(entity =>
        {
            entity.Property(a => a.FileName).IsRequired().HasMaxLength(500);
            entity.Property(a => a.ContentType).IsRequired().HasMaxLength(200);
            entity.Property(a => a.FilePath).IsRequired().HasMaxLength(1000);

            entity.HasIndex(a => a.TaskItemId);
            entity.HasIndex(a => a.UploadedByUserId);

            entity.HasOne(a => a.TaskItem)
                .WithMany(t => t.Attachments)
                .HasForeignKey(a => a.TaskItemId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(a => a.UploadedBy)
                .WithMany(u => u.TaskAttachments)
                .HasForeignKey(a => a.UploadedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TaskTemplate>(entity =>
        {
            entity.Property(t => t.Title).IsRequired().HasMaxLength(300);
            entity.Property(t => t.Description).HasMaxLength(4000);
            entity.Property(t => t.Priority)
                .HasConversion<string>()
                .HasMaxLength(20);

            entity.HasIndex(t => t.ProjectId);
            entity.HasIndex(t => t.CreatedByUserId);

            entity.HasOne(t => t.Project)
                .WithMany(p => p.Templates)
                .HasForeignKey(t => t.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(t => t.CreatedByUser)
                .WithMany(u => u.TaskTemplates)
                .HasForeignKey(t => t.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RecurringTaskRule>(entity =>
        {
            entity.Property(r => r.Frequency)
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.HasIndex(r => r.TaskItemId).IsUnique();
            entity.HasIndex(r => r.IsActive);

            entity.HasOne(r => r.TaskItem)
                .WithOne()
                .HasForeignKey<RecurringTaskRule>(r => r.TaskItemId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.ToTable(t => t.HasCheckConstraint(
                "CK_RecurringTaskRules_Frequency",
                "\"Frequency\" IN ('Daily', 'Weekly', 'Monthly')"));
        });

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.Property(n => n.Title).IsRequired().HasMaxLength(200);
            entity.Property(n => n.Message).HasMaxLength(2000);

            entity.HasOne(n => n.User)
                .WithMany(u => u.Notifications)
                .HasForeignKey(n => n.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(n => n.Project)
                .WithMany()
                .HasForeignKey(n => n.ProjectId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ActivityLog>(entity =>
        {
            entity.Property(a => a.Action).IsRequired().HasMaxLength(100);
            entity.Property(a => a.Details).HasMaxLength(2000);

            entity.HasIndex(a => a.ProjectId);

            entity.HasOne(a => a.Project)
                .WithMany(p => p.ActivityLogs)
                .HasForeignKey(a => a.ProjectId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(a => a.User)
                .WithMany(u => u.ActivityLogs)
                .HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.SetNull);
        });
    }
}
