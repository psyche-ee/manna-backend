using manna_backend.DTOs;
using manna_backend.Services;
using Microsoft.EntityFrameworkCore;

namespace manna_backend.Tests;

public class AccountActivationTests
{
    [Fact]
    public async Task RegistrationCreatesAnInactiveUserAndSendsAnActivationEmail()
    {
        using var harness = new TestHarness();

        var result = await harness.Auth.RegisterAsync(new RegisterRequest(
            "Ada@Example.com",
            "secret123",
            " Ada Lovelace ",
            "/invitations/accept?token=invite-token"));

        Assert.NotNull(result);
        Assert.Equal("ada@example.com", result!.Email);
        Assert.True(result.EmailSent);

        var user = await harness.Db.Users.SingleAsync(u => u.Email == "ada@example.com");
        Assert.Equal("Ada Lovelace", user.FullName);
        Assert.False(user.IsActive);
        Assert.Null(user.ActivatedAt);
        Assert.False(string.IsNullOrWhiteSpace(user.ActivationTokenHash));
        Assert.NotNull(user.ActivationTokenExpiresAt);
        Assert.NotNull(user.ActivationSentAt);

        var email = harness.Email.LastActivationMessage;
        Assert.NotNull(email);
        Assert.Equal("Ada Lovelace", email!.FullName);
        Assert.StartsWith("http://localhost:5173/activate?token=", email.ActivationLink);
        Assert.Contains("returnUrl=%2Finvitations%2Faccept%3Ftoken%3Dinvite-token", email.ActivationLink);
        Assert.NotEqual(ActivationToken.FromLastEmail(harness.Email), user.ActivationTokenHash);
        Assert.Equal(1, harness.Email.ActivationSendCount);
    }

    [Fact]
    public async Task LoginIsRejectedUntilTheAccountIsActivated()
    {
        using var harness = new TestHarness();
        await harness.Auth.RegisterAsync(new RegisterRequest("ada@example.com", "secret123", "Ada"));

        var login = await harness.Auth.LoginAsync(new LoginRequest("ada@example.com", "secret123"));

        Assert.Equal(LoginOutcome.AccountNotActivated, login.Outcome);
        Assert.Null(login.Session);
    }

    [Fact]
    public async Task ActivationReturnsASessionAndAllowsPasswordLogin()
    {
        using var harness = new TestHarness();
        await harness.Auth.RegisterAsync(new RegisterRequest("ada@example.com", "secret123", "Ada"));
        var token = ActivationToken.FromLastEmail(harness.Email);

        var activated = await harness.Auth.ActivateAsync(token);

        Assert.NotNull(activated);
        Assert.False(string.IsNullOrWhiteSpace(activated!.Token));

        var user = await harness.Db.Users.SingleAsync(u => u.Email == "ada@example.com");
        Assert.True(user.IsActive);
        Assert.NotNull(user.ActivatedAt);
        Assert.Null(user.ActivationTokenHash);
        Assert.Null(user.ActivationTokenExpiresAt);
        Assert.Null(user.ActivationSentAt);

        var login = await harness.Auth.LoginAsync(new LoginRequest("ada@example.com", "secret123"));
        Assert.Equal(LoginOutcome.Success, login.Outcome);
        Assert.NotNull(login.Session);
    }

    [Fact]
    public async Task AnActivationTokenCannotBeUsedTwice()
    {
        using var harness = new TestHarness();
        await harness.Auth.RegisterAsync(new RegisterRequest("ada@example.com", "secret123", "Ada"));
        var token = ActivationToken.FromLastEmail(harness.Email);

        Assert.NotNull(await harness.Auth.ActivateAsync(token));
        Assert.Null(await harness.Auth.ActivateAsync(token));
    }

    [Fact]
    public async Task AnExpiredActivationTokenIsRejected()
    {
        using var harness = new TestHarness();
        await harness.Auth.RegisterAsync(new RegisterRequest("ada@example.com", "secret123", "Ada"));
        var token = ActivationToken.FromLastEmail(harness.Email);

        var user = await harness.Db.Users.SingleAsync();
        user.ActivationTokenExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        await harness.Db.SaveChangesAsync();

        Assert.Null(await harness.Auth.ActivateAsync(token));

        user = await harness.Db.Users.SingleAsync();
        Assert.False(user.IsActive);
        Assert.Null(user.ActivationTokenHash);
    }

    [Fact]
    public async Task ResendingActivationReplacesThePreviousLink()
    {
        using var harness = new TestHarness();
        await harness.Auth.RegisterAsync(new RegisterRequest("ada@example.com", "secret123", "Ada"));
        var firstToken = ActivationToken.FromLastEmail(harness.Email);

        await harness.Auth.ResendActivationAsync("ada@example.com", "/projects/new");
        var secondToken = ActivationToken.FromLastEmail(harness.Email);

        Assert.NotEqual(firstToken, secondToken);
        Assert.Equal(2, harness.Email.ActivationSendCount);
        Assert.Contains("returnUrl=%2Fprojects%2Fnew", harness.Email.LastActivationMessage!.ActivationLink);

        Assert.Null(await harness.Auth.ActivateAsync(firstToken));
        Assert.NotNull(await harness.Auth.ActivateAsync(secondToken));
    }

    [Fact]
    public async Task ResendingDoesNotSendForAnUnknownOrActiveAccount()
    {
        using var harness = new TestHarness();
        harness.AddUser("active@example.com", "Active User");

        var unknown = await harness.Auth.ResendActivationAsync("missing@example.com", null);
        var active = await harness.Auth.ResendActivationAsync("active@example.com", null);

        Assert.True(unknown.Sent);
        Assert.True(active.Sent);
        Assert.Equal(0, harness.Email.ActivationSendCount);
    }

    [Fact]
    public async Task AVerifiedGoogleSignInActivatesAPendingPasswordAccount()
    {
        using var harness = new TestHarness();
        await harness.Auth.RegisterAsync(new RegisterRequest("ada@example.com", "secret123", "Ada"));

        var google = await harness.Auth.LoginWithGoogleAsync("ada@example.com", "Ada Lovelace");

        Assert.NotNull(google);
        var user = await harness.Db.Users.SingleAsync();
        Assert.True(user.IsActive);
        Assert.NotNull(user.ActivatedAt);
        Assert.Null(user.ActivationTokenHash);
    }

    [Fact]
    public async Task RegistrationRejectsShortPasswords()
    {
        using var harness = new TestHarness();

        await Assert.ThrowsAsync<manna_backend.Exceptions.ValidationFailedException>(() =>
            harness.Auth.RegisterAsync(new RegisterRequest("ada@example.com", "short", "Ada")));

        Assert.Equal(0, await harness.Db.Users.CountAsync());
    }
}
