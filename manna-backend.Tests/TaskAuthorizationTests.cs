using manna_backend.DTOs;
using manna_backend.Enums;
using manna_backend.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace manna_backend.Tests;

public class TaskAuthorizationTests
{
    [Fact]
    public async Task OnlyManagersAndAdminsCreateTasks_AndAssigneesMustBeActiveMembers()
    {
        using var harness = new TestHarness();
        var alice = harness.AddUser("alice@example.com", "Alice");
        var bob = harness.AddUser("bob@example.com", "Bob");
        var dave = harness.AddUser("dave@example.com", "Dave");

        var project = await harness.Projects.CreateProjectAsync(
            new CreateProjectRequest("Alpha", null), alice.Id);
        await harness.AddMembershipAsync(project.Id, bob.Id, ProjectRole.Member);

        await Assert.ThrowsAsync<ForbiddenException>(
            () => harness.Tasks.CreateAsync(
                project.Id, new CreateTaskRequest("Member task", null, null), bob.Id));

        var task = await harness.Tasks.CreateAsync(
            project.Id, new CreateTaskRequest("Admin task", null, null), alice.Id);

        Assert.Equal(TaskItemStatus.Pending, task.Status);

        await Assert.ThrowsAsync<ValidationFailedException>(
            () => harness.Tasks.AssignUsersAsync(task.Id, new List<Guid> { dave.Id }, alice.Id));

        var assigned = await harness.Tasks.AssignUsersAsync(
            task.Id, new List<Guid> { bob.Id }, alice.Id);

        var assignment = Assert.Single(assigned.Assignments, a => a.EndedAt == null);
        Assert.Equal(bob.Id, assignment.UserId);
        Assert.Equal(TaskItemStatus.Pending, assignment.Status);
    }

    [Fact]
    public async Task AssigneeChanges_EndPreviousAssignmentsAndPreserveHistory()
    {
        using var harness = new TestHarness();
        var alice = harness.AddUser("alice@example.com", "Alice");
        var bob = harness.AddUser("bob@example.com", "Bob");
        var carol = harness.AddUser("carol@example.com", "Carol");

        var project = await harness.Projects.CreateProjectAsync(
            new CreateProjectRequest("Alpha", null), alice.Id);
        await harness.AddMembershipAsync(project.Id, bob.Id, ProjectRole.Member);
        await harness.AddMembershipAsync(project.Id, carol.Id, ProjectRole.Member);

        var task = await harness.Tasks.CreateAsync(
            project.Id, new CreateTaskRequest("Task", null, null), alice.Id);

        var first = await harness.Tasks.AssignUsersAsync(task.Id, new List<Guid> { bob.Id }, alice.Id);
        var bobAssignmentId = first.Assignments.Single(a => a.EndedAt == null).Id;

        var second = await harness.Tasks.AssignUsersAsync(task.Id, new List<Guid> { carol.Id }, alice.Id);

        var bobAssignment = second.Assignments.Single(a => a.Id == bobAssignmentId);
        Assert.NotNull(bobAssignment.EndedAt);
        Assert.Equal(TaskItemStatus.Cancelled, bobAssignment.Status);

        var active = Assert.Single(second.Assignments, a => a.EndedAt == null);
        Assert.Equal(carol.Id, active.UserId);

        var storedAssignments = await harness.Db.TaskAssignments
            .Where(a => a.TaskItemId == task.Id)
            .ToListAsync();

        Assert.Equal(2, storedAssignments.Count);
        Assert.Single(storedAssignments, a => a.EndedAt == null);
    }

    [Fact]
    public async Task MembersCanOnlyUpdateTheirOwnAssignment_AndTaskReviewWaitsForAllAssignments()
    {
        using var harness = new TestHarness();
        var alice = harness.AddUser("alice@example.com", "Alice");
        var bob = harness.AddUser("bob@example.com", "Bob");
        var carol = harness.AddUser("carol@example.com", "Carol");

        var project = await harness.Projects.CreateProjectAsync(
            new CreateProjectRequest("Alpha", null), alice.Id);
        await harness.AddMembershipAsync(project.Id, bob.Id, ProjectRole.Member);
        await harness.AddMembershipAsync(project.Id, carol.Id, ProjectRole.Member);

        var task = await harness.Tasks.CreateAsync(
            project.Id, new CreateTaskRequest("Task", null, null), alice.Id);

        var assigned = await harness.Tasks.AssignUsersAsync(
            task.Id, new List<Guid> { bob.Id, carol.Id }, alice.Id);

        var bobAssignment = assigned.Assignments.Single(a => a.UserId == bob.Id && a.EndedAt == null);
        var carolAssignment = assigned.Assignments.Single(a => a.UserId == carol.Id && a.EndedAt == null);

        await Assert.ThrowsAsync<ForbiddenException>(
            () => harness.Tasks.UpdateAssignmentStatusAsync(
                task.Id, carolAssignment.Id, TaskItemStatus.InProgress, bob.Id));

        var bobInProgress = await harness.Tasks.UpdateAssignmentStatusAsync(
            task.Id, bobAssignment.Id, TaskItemStatus.InProgress, bob.Id);
        Assert.Equal(TaskItemStatus.InProgress, bobInProgress.Status);

        var bobSubmitted = await harness.Tasks.SubmitForReviewAsync(task.Id, bob.Id);
        Assert.Equal(TaskItemStatus.InProgress, bobSubmitted.Status);

        var carolInProgress = await harness.Tasks.UpdateAssignmentStatusAsync(
            task.Id, carolAssignment.Id, TaskItemStatus.InProgress, carol.Id);
        Assert.Equal(TaskItemStatus.InProgress, carolInProgress.Status);

        var carolSubmitted = await harness.Tasks.SubmitForReviewAsync(task.Id, carol.Id);
        Assert.Equal(TaskItemStatus.ForReview, carolSubmitted.Status);

        var approved = await harness.Tasks.ApproveAsync(task.Id, alice.Id);
        Assert.Equal(TaskItemStatus.Completed, approved.Status);
        Assert.All(approved.Assignments.Where(a => a.EndedAt == null),
            a => Assert.Equal(TaskItemStatus.Completed, a.Status));
    }

    [Fact]
    public async Task RemovingMember_EndsTheirActiveAssignments_AndBlocksFurtherAccess()
    {
        using var harness = new TestHarness();
        var alice = harness.AddUser("alice@example.com", "Alice");
        var bob = harness.AddUser("bob@example.com", "Bob");
        var carol = harness.AddUser("carol@example.com", "Carol");

        var project = await harness.Projects.CreateProjectAsync(
            new CreateProjectRequest("Alpha", null), alice.Id);
        await harness.AddMembershipAsync(project.Id, bob.Id, ProjectRole.Member);
        await harness.AddMembershipAsync(project.Id, carol.Id, ProjectRole.Member);

        var task = await harness.Tasks.CreateAsync(
            project.Id, new CreateTaskRequest("Task", null, null), alice.Id);
        var assigned = await harness.Tasks.AssignUsersAsync(
            task.Id, new List<Guid> { bob.Id, carol.Id }, alice.Id);

        var bobAssignmentId = assigned.Assignments.Single(a => a.UserId == bob.Id).Id;

        await harness.Projects.RemoveMemberAsync(project.Id, bob.Id, alice.Id);

        var bobAssignment = await harness.Db.TaskAssignments.SingleAsync(a => a.Id == bobAssignmentId);
        Assert.NotNull(bobAssignment.EndedAt);
        Assert.Equal(TaskItemStatus.Cancelled, bobAssignment.Status);

        var carolAssignment = await harness.Db.TaskAssignments
            .SingleAsync(a => a.TaskItemId == task.Id && a.UserId == carol.Id);
        Assert.Null(carolAssignment.EndedAt);

        await Assert.ThrowsAsync<NotFoundException>(
            () => harness.Tasks.GetTaskAsync(task.Id, bob.Id));
    }

    [Fact]
    public async Task CrossProjectAccess_IsDeniedEvenWhenTheUserBelongsToAnotherProject()
    {
        using var harness = new TestHarness();
        var alice = harness.AddUser("alice@example.com", "Alice");
        var bob = harness.AddUser("bob@example.com", "Bob");
        var dave = harness.AddUser("dave@example.com", "Dave");

        var alpha = await harness.Projects.CreateProjectAsync(
            new CreateProjectRequest("Alpha", null), alice.Id);
        await harness.AddMembershipAsync(alpha.Id, bob.Id, ProjectRole.Member);
        var alphaTask = await harness.Tasks.CreateAsync(
            alpha.Id, new CreateTaskRequest("Alpha task", null, null), alice.Id);

        var beta = await harness.Projects.CreateProjectAsync(
            new CreateProjectRequest("Beta", null), dave.Id);
        var betaTask = await harness.Tasks.CreateAsync(
            beta.Id, new CreateTaskRequest("Beta task", null, null), dave.Id);

        var alphaTaskForBob = await harness.Tasks.GetTaskAsync(alphaTask.Id, bob.Id);
        Assert.Equal(alpha.Id, alphaTaskForBob.ProjectId);

        await Assert.ThrowsAsync<NotFoundException>(
            () => harness.Tasks.GetTaskAsync(betaTask.Id, bob.Id));
        await Assert.ThrowsAsync<NotFoundException>(
            () => harness.Tasks.GetProjectTasksAsync(beta.Id, bob.Id));
        await Assert.ThrowsAsync<NotFoundException>(
            () => harness.Tasks.UpdateAsync(
                betaTask.Id, new UpdateTaskRequest("Hijacked", null, null), bob.Id));
    }
}
