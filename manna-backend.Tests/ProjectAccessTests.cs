using manna_backend.DTOs;
using manna_backend.Enums;
using manna_backend.Exceptions;

namespace manna_backend.Tests;

public class ProjectAccessTests
{
    [Fact]
    public async Task ProjectCreation_AssignsCreatorAsAdmin_AndRolesAreScopedPerProject()
    {
        using var harness = new TestHarness();
        var alice = harness.AddUser("alice@example.com", "Alice");
        var bob = harness.AddUser("bob@example.com", "Bob");

        var alpha = await harness.Projects.CreateProjectAsync(
            new CreateProjectRequest("Alpha", "First project"), alice.Id);

        Assert.Equal(ProjectRole.Admin, alpha.CurrentUserRole);

        await harness.AddMembershipAsync(alpha.Id, bob.Id, ProjectRole.Manager);

        var beta = await harness.Projects.CreateProjectAsync(
            new CreateProjectRequest("Beta", null), bob.Id);

        Assert.Equal(ProjectRole.Admin, beta.CurrentUserRole);

        var bobInAlpha = await harness.Projects.GetProjectAsync(alpha.Id, bob.Id);
        Assert.Equal(ProjectRole.Manager, bobInAlpha.CurrentUserRole);

        var aliceInBeta = await Assert.ThrowsAsync<NotFoundException>(
            () => harness.Projects.GetProjectAsync(beta.Id, alice.Id));
        Assert.Equal("Project not found.", aliceInBeta.Message);
    }

    [Fact]
    public async Task NonMembers_CannotReadProjectMembersOrTasks()
    {
        using var harness = new TestHarness();
        var alice = harness.AddUser("alice@example.com", "Alice");
        var bob = harness.AddUser("bob@example.com", "Bob");

        var project = await harness.Projects.CreateProjectAsync(
            new CreateProjectRequest("Alpha", null), alice.Id);

        await Assert.ThrowsAsync<NotFoundException>(
            () => harness.Projects.GetMembersAsync(project.Id, bob.Id));
        await Assert.ThrowsAsync<NotFoundException>(
            () => harness.Projects.GetActivityAsync(project.Id, bob.Id));
        await Assert.ThrowsAsync<NotFoundException>(
            () => harness.Tasks.GetProjectTasksAsync(project.Id, bob.Id));
    }

    [Fact]
    public async Task LastAdminIsProtected_AndAdministrationCanBeTransferredSafely()
    {
        using var harness = new TestHarness();
        var alice = harness.AddUser("alice@example.com", "Alice");
        var bob = harness.AddUser("bob@example.com", "Bob");

        var project = await harness.Projects.CreateProjectAsync(
            new CreateProjectRequest("Alpha", null), alice.Id);
        await harness.AddMembershipAsync(project.Id, bob.Id, ProjectRole.Member);

        await Assert.ThrowsAsync<ConflictException>(
            () => harness.Projects.RemoveMemberAsync(project.Id, alice.Id, alice.Id));

        await Assert.ThrowsAsync<ValidationFailedException>(
            () => harness.Projects.UpdateMemberRoleAsync(project.Id, bob.Id, ProjectRole.Admin, alice.Id));

        await Assert.ThrowsAsync<ConflictException>(
            () => harness.Projects.UpdateMemberRoleAsync(project.Id, alice.Id, ProjectRole.Member, alice.Id));

        await harness.Projects.TransferAdministrationAsync(
            project.Id,
            new TransferAdministrationRequest(bob.Id, ProjectRole.Member),
            alice.Id);

        var aliceMembership = await harness.Projects.GetProjectAsync(project.Id, alice.Id);
        var bobMembership = await harness.Projects.GetProjectAsync(project.Id, bob.Id);

        Assert.Equal(ProjectRole.Member, aliceMembership.CurrentUserRole);
        Assert.Equal(ProjectRole.Admin, bobMembership.CurrentUserRole);

        await Assert.ThrowsAsync<ForbiddenException>(
            () => harness.Projects.RemoveMemberAsync(project.Id, bob.Id, alice.Id));

        await harness.Projects.RemoveMemberAsync(project.Id, alice.Id, bob.Id);

        var members = await harness.Projects.GetMembersAsync(project.Id, bob.Id);
        Assert.Single(members);
        Assert.Equal(bob.Id, members[0].UserId);
    }

    [Fact]
    public async Task ArchivedProjects_RejectNewInvitationsAndTasks()
    {
        using var harness = new TestHarness();
        var alice = harness.AddUser("alice@example.com", "Alice");
        var bob = harness.AddUser("bob@example.com", "Bob");

        var project = await harness.Projects.CreateProjectAsync(
            new CreateProjectRequest("Alpha", null), alice.Id);

        await harness.Projects.ArchiveProjectAsync(project.Id, alice.Id);

        await Assert.ThrowsAsync<ConflictException>(
            () => harness.Tasks.CreateAsync(project.Id, new CreateTaskRequest("Task", null, null), alice.Id));

        await Assert.ThrowsAsync<ConflictException>(
            () => harness.Invitations.CreateAsync(
                project.Id,
                new CreateInvitationRequest(bob.Email, ProjectRole.Member),
                alice.Id));
    }
}
