using manna_backend.DTOs;
using manna_backend.Enums;
using manna_backend.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace manna_backend.Tests;

public class InvitationTests
{
    [Fact]
    public async Task OnlyAdminsCanInvite_AndAdminRoleCannotBeInvited()
    {
        using var harness = new TestHarness();
        var alice = harness.AddUser("alice@example.com", "Alice");
        var bob = harness.AddUser("bob@example.com", "Bob");
        var carol = harness.AddUser("carol@example.com", "Carol");

        var project = await harness.Projects.CreateProjectAsync(
            new CreateProjectRequest("Alpha", null), alice.Id);
        await harness.AddMembershipAsync(project.Id, bob.Id, ProjectRole.Member);

        await Assert.ThrowsAsync<ForbiddenException>(
            () => harness.Invitations.CreateAsync(
                project.Id,
                new CreateInvitationRequest(carol.Email, ProjectRole.Member),
                bob.Id));

        await Assert.ThrowsAsync<NotFoundException>(
            () => harness.Invitations.CreateAsync(
                project.Id,
                new CreateInvitationRequest(carol.Email, ProjectRole.Member),
                carol.Id));

        await Assert.ThrowsAsync<ValidationFailedException>(
            () => harness.Invitations.CreateAsync(
                project.Id,
                new CreateInvitationRequest(carol.Email, ProjectRole.Admin),
                alice.Id));

        var created = await harness.Invitations.CreateAsync(
            project.Id,
            new CreateInvitationRequest(carol.Email, ProjectRole.Manager),
            alice.Id);

        Assert.Equal(ProjectRole.Manager, created.Invitation.Role);
        Assert.Equal(InvitationStatus.Pending, created.Invitation.Status);
        Assert.True(created.EmailDelivery.Sent);
    }

    [Fact]
    public async Task InvitationTokenIsHashed_AndAcceptanceIsSingleUseAndEmailBound()
    {
        using var harness = new TestHarness();
        var alice = harness.AddUser("alice@example.com", "Alice");
        var bob = harness.AddUser("bob@example.com", "Bob");
        var carol = harness.AddUser("carol@example.com", "Carol");

        var project = await harness.Projects.CreateProjectAsync(
            new CreateProjectRequest("Alpha", null), alice.Id);

        await harness.Invitations.CreateAsync(
            project.Id,
            new CreateInvitationRequest(bob.Email, ProjectRole.Member),
            alice.Id);

        var rawToken = InvitationToken.FromLastEmail(harness.Email);
        var stored = await harness.Db.ProjectInvitations.SingleAsync();

        Assert.NotEqual(rawToken, stored.TokenHash);
        Assert.Equal(64, stored.TokenHash.Length);
        Assert.Equal(32, Convert.FromHexString(stored.TokenHash).Length);

        await Assert.ThrowsAsync<ConflictException>(
            () => harness.Invitations.CreateAsync(
                project.Id,
                new CreateInvitationRequest(bob.Email, ProjectRole.Manager),
                alice.Id));

        var preview = await harness.Invitations.PreviewAsync(rawToken);
        Assert.True(preview.CanAccept);
        Assert.Equal(bob.Email, preview.Email);
        Assert.Equal(ProjectRole.Member, preview.Role);

        await Assert.ThrowsAsync<ForbiddenException>(
            () => harness.Invitations.AcceptAsync(rawToken, carol.Id));

        var accepted = await harness.Invitations.AcceptAsync(rawToken, bob.Id);
        Assert.Equal(project.Id, accepted.ProjectId);
        Assert.Equal(ProjectRole.Member, accepted.Role);

        var membership = await harness.Db.ProjectMembers
            .SingleAsync(m => m.ProjectId == project.Id && m.UserId == bob.Id);
        Assert.True(membership.IsActive);
        Assert.Null(membership.RemovedAt);
        Assert.Equal(ProjectRole.Member, membership.Role);

        stored = await harness.Db.ProjectInvitations.SingleAsync();
        Assert.Equal(InvitationStatus.Accepted, stored.Status);
        Assert.NotNull(stored.AcceptedAt);

        await Assert.ThrowsAsync<ConflictException>(
            () => harness.Invitations.AcceptAsync(rawToken, bob.Id));

        await Assert.ThrowsAsync<ConflictException>(
            () => harness.Invitations.CreateAsync(
                project.Id,
                new CreateInvitationRequest(bob.Email, ProjectRole.Member),
                alice.Id));
    }

    [Fact]
    public async Task ExpiredInvitations_CannotBePreviewedAsAcceptableOrAccepted()
    {
        using var harness = new TestHarness();
        var alice = harness.AddUser("alice@example.com", "Alice");
        var bob = harness.AddUser("bob@example.com", "Bob");

        var project = await harness.Projects.CreateProjectAsync(
            new CreateProjectRequest("Alpha", null), alice.Id);

        await harness.Invitations.CreateAsync(
            project.Id,
            new CreateInvitationRequest(bob.Email, ProjectRole.Member),
            alice.Id);

        var rawToken = InvitationToken.FromLastEmail(harness.Email);
        var invitation = await harness.Db.ProjectInvitations.SingleAsync();
        invitation.ExpiresAt = DateTime.UtcNow.AddDays(-1);
        await harness.Db.SaveChangesAsync();

        var preview = await harness.Invitations.PreviewAsync(rawToken);
        Assert.False(preview.CanAccept);
        Assert.Equal(InvitationStatus.Expired, preview.Status);

        await Assert.ThrowsAsync<ConflictException>(
            () => harness.Invitations.AcceptAsync(rawToken, bob.Id));

        invitation = await harness.Db.ProjectInvitations.SingleAsync();
        Assert.Equal(InvitationStatus.Expired, invitation.Status);
    }

    [Fact]
    public async Task RemovedMemberCanBeReinvited_AndReactivatesMembership()
    {
        using var harness = new TestHarness();
        var alice = harness.AddUser("alice@example.com", "Alice");
        var bob = harness.AddUser("bob@example.com", "Bob");

        var project = await harness.Projects.CreateProjectAsync(
            new CreateProjectRequest("Alpha", null), alice.Id);
        await harness.AddMembershipAsync(project.Id, bob.Id, ProjectRole.Member);

        await harness.Projects.RemoveMemberAsync(project.Id, bob.Id, alice.Id);

        await harness.Invitations.CreateAsync(
            project.Id,
            new CreateInvitationRequest(bob.Email, ProjectRole.Manager),
            alice.Id);

        var rawToken = InvitationToken.FromLastEmail(harness.Email);
        await harness.Invitations.AcceptAsync(rawToken, bob.Id);

        var membership = await harness.Db.ProjectMembers
            .SingleAsync(m => m.ProjectId == project.Id && m.UserId == bob.Id);

        Assert.True(membership.IsActive);
        Assert.Null(membership.RemovedAt);
        Assert.Equal(ProjectRole.Manager, membership.Role);
        Assert.Single(await harness.Db.ProjectMembers
            .Where(m => m.ProjectId == project.Id && m.UserId == bob.Id)
            .ToListAsync());
    }
}
