using manna_backend.DTOs;
using manna_backend.Exceptions;
using manna_backend.Services;
using Microsoft.EntityFrameworkCore;

namespace manna_backend.Tests;

public class PasswordManagementTests
{
    [Fact]
    public async Task ChangingPasswordRequiresTheCurrentPasswordAndSendsAConfirmationEmail()
    {
        using var harness = new TestHarness();
        var user = await CreateActiveUserAsync(harness);

        var rejected = await harness.Auth.ChangePasswordAsync(user.Id, "wrong-password", "new-secret-123");

        Assert.Equal(PasswordChangeOutcome.IncorrectPassword, rejected.Outcome);
        Assert.Null(rejected.Email);
        Assert.Equal(LoginOutcome.Success, (await harness.Auth.LoginAsync(
            new LoginRequest("ada@example.com", "secret123"))).Outcome);

        var changed = await harness.Auth.ChangePasswordAsync(user.Id, "secret123", "new-secret-123");

        Assert.Equal(PasswordChangeOutcome.Success, changed.Outcome);
        Assert.True(changed.Email!.Sent);
        Assert.Equal(1, harness.Email.PasswordChangedSendCount);
        Assert.Equal("ada@example.com", harness.Email.LastPasswordChangedMessage!.ToEmail);
        Assert.Contains("/forgot-password", harness.Email.LastPasswordChangedMessage.AccountSecurityUrl);

        var dbUser = await harness.Db.Users.SingleAsync(u => u.Id == user.Id);
        Assert.NotNull(dbUser.PasswordChangedAt);

        Assert.Equal(LoginOutcome.InvalidCredentials, (await harness.Auth.LoginAsync(
            new LoginRequest("ada@example.com", "secret123"))).Outcome);
        Assert.Equal(LoginOutcome.Success, (await harness.Auth.LoginAsync(
            new LoginRequest("ada@example.com", "new-secret-123"))).Outcome);
    }

    [Fact]
    public async Task ChangingPasswordRejectsReusingTheCurrentPassword()
    {
        using var harness = new TestHarness();
        var user = await CreateActiveUserAsync(harness);

        var result = await harness.Auth.ChangePasswordAsync(user.Id, "secret123", "secret123");

        Assert.Equal(PasswordChangeOutcome.PasswordUnchanged, result.Outcome);
        Assert.Null(result.Email);
        Assert.Equal(0, harness.Email.PasswordChangedSendCount);
    }

    [Fact]
    public async Task AGoogleOnlyAccountCanSetItsFirstPassword()
    {
        using var harness = new TestHarness();
        var google = await harness.Auth.LoginWithGoogleAsync("ada@example.com", "Ada Lovelace");

        Assert.NotNull(google);
        Assert.False(google!.HasPassword);

        var user = await harness.Db.Users.SingleAsync();
        var result = await harness.Auth.ChangePasswordAsync(user.Id, null, "new-secret-123");

        Assert.Equal(PasswordChangeOutcome.Success, result.Outcome);
        Assert.Equal(LoginOutcome.Success, (await harness.Auth.LoginAsync(
            new LoginRequest("ada@example.com", "new-secret-123"))).Outcome);
        Assert.True((await harness.Db.Users.SingleAsync()).PasswordHash.Length > 0);
    }

    [Fact]
    public async Task PasswordResetTokensAreHashedSingleUseAndChangeThePassword()
    {
        using var harness = new TestHarness();
        var user = await CreateActiveUserAsync(harness);

        var sent = await harness.Auth.RequestPasswordResetAsync("ADA@example.com");
        var rawToken = PasswordResetToken.FromLastEmail(harness.Email);

        Assert.True(sent.Sent);
        Assert.Equal(1, harness.Email.PasswordResetSendCount);
        Assert.Equal("ada@example.com", harness.Email.LastPasswordResetMessage!.ToEmail);
        Assert.StartsWith("http://localhost:5173/reset-password?token=", harness.Email.LastPasswordResetMessage.ResetLink);

        var pending = await harness.Db.Users.SingleAsync(u => u.Id == user.Id);
        Assert.NotNull(pending.PasswordResetTokenHash);
        Assert.NotEqual(rawToken, pending.PasswordResetTokenHash);
        Assert.NotNull(pending.PasswordResetTokenExpiresAt);
        Assert.NotNull(pending.PasswordResetSentAt);

        var reset = await harness.Auth.ResetPasswordAsync(rawToken, "brand-new-123");

        Assert.Equal(PasswordResetOutcome.Success, reset.Outcome);
        Assert.True(reset.Email!.Sent);
        Assert.Equal(1, harness.Email.PasswordChangedSendCount);

        var stored = await harness.Db.Users.SingleAsync(u => u.Id == user.Id);
        Assert.Null(stored.PasswordResetTokenHash);
        Assert.Null(stored.PasswordResetTokenExpiresAt);
        Assert.Null(stored.PasswordResetSentAt);

        Assert.Equal(LoginOutcome.InvalidCredentials, (await harness.Auth.LoginAsync(
            new LoginRequest("ada@example.com", "secret123"))).Outcome);
        Assert.Equal(LoginOutcome.Success, (await harness.Auth.LoginAsync(
            new LoginRequest("ada@example.com", "brand-new-123"))).Outcome);

        Assert.Equal(PasswordResetOutcome.InvalidToken, (await harness.Auth.ResetPasswordAsync(rawToken, "another-123")).Outcome);
    }

    [Fact]
    public async Task AnExpiredPasswordResetTokenIsRejectedAndCleared()
    {
        using var harness = new TestHarness();
        var user = await CreateActiveUserAsync(harness);

        await harness.Auth.RequestPasswordResetAsync("ada@example.com");
        var token = PasswordResetToken.FromLastEmail(harness.Email);

        var dbUser = await harness.Db.Users.SingleAsync(u => u.Id == user.Id);
        dbUser.PasswordResetTokenExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        await harness.Db.SaveChangesAsync();

        var result = await harness.Auth.ResetPasswordAsync(token, "brand-new-123");

        Assert.Equal(PasswordResetOutcome.InvalidToken, result.Outcome);

        dbUser = await harness.Db.Users.SingleAsync(u => u.Id == user.Id);
        Assert.Null(dbUser.PasswordResetTokenHash);
        Assert.Null(dbUser.PasswordResetTokenExpiresAt);
        Assert.Null(dbUser.PasswordResetSentAt);
        Assert.Equal(LoginOutcome.Success, (await harness.Auth.LoginAsync(
            new LoginRequest("ada@example.com", "secret123"))).Outcome);
    }

    [Fact]
    public async Task PasswordResetIsNotSentForUnknownInactiveOrExternalAccounts()
    {
        using var harness = new TestHarness();

        await harness.Auth.RegisterAsync(new RegisterRequest("pending@example.com", "secret123", "Pending"));
        await harness.Auth.LoginWithGoogleAsync("google@example.com", "Google User");

        var unknown = await harness.Auth.RequestPasswordResetAsync("missing@example.com");
        var pending = await harness.Auth.RequestPasswordResetAsync("pending@example.com");
        var google = await harness.Auth.RequestPasswordResetAsync("google@example.com");

        Assert.True(unknown.Sent);
        Assert.True(pending.Sent);
        Assert.True(google.Sent);
        Assert.Equal(0, harness.Email.PasswordResetSendCount);
    }

    [Fact]
    public async Task AWeakNewPasswordIsRejectedWithoutConsumingTheResetToken()
    {
        using var harness = new TestHarness();
        await CreateActiveUserAsync(harness);

        await harness.Auth.RequestPasswordResetAsync("ada@example.com");
        var token = PasswordResetToken.FromLastEmail(harness.Email);

        await Assert.ThrowsAsync<ValidationFailedException>(
            () => harness.Auth.ResetPasswordAsync(token, "short"));

        var pending = await harness.Db.Users.SingleAsync();
        Assert.NotNull(pending.PasswordResetTokenHash);

        Assert.Equal(PasswordResetOutcome.Success, (await harness.Auth.ResetPasswordAsync(token, "long-enough-123")).Outcome);
    }

    private static async Task<manna_backend.Entities.User> CreateActiveUserAsync(TestHarness harness)
    {
        await harness.Auth.RegisterAsync(new RegisterRequest("ada@example.com", "secret123", "Ada Lovelace"));
        var token = ActivationToken.FromLastEmail(harness.Email);
        await harness.Auth.ActivateAsync(token);

        return await harness.Db.Users.SingleAsync(u => u.Email == "ada@example.com");
    }
}
