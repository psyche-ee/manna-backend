using Microsoft.EntityFrameworkCore;

namespace manna_backend.Tests;

public class GoogleAuthTests
{
    [Fact]
    public async Task FirstGoogleSignInCreatesAnAccountWithoutAPassword()
    {
        using var harness = new TestHarness();

        var result = await harness.Auth.LoginWithGoogleAsync("Ada@Example.com", "Ada Lovelace");

        Assert.NotNull(result);
        Assert.Equal("ada@example.com", result!.Email);
        Assert.Equal("Ada Lovelace", result.FullName);
        Assert.False(string.IsNullOrWhiteSpace(result.Token));

        var user = await harness.Db.Users.SingleAsync(u => u.Email == "ada@example.com");
        Assert.Empty(user.PasswordHash);
        Assert.Equal(result.UserId, user.Id);
    }

    [Fact]
    public async Task GoogleSignInLinksToAnExistingPasswordAccount()
    {
        using var harness = new TestHarness();
        var existing = harness.AddUser("ada@example.com", "Ada");

        var result = await harness.Auth.LoginWithGoogleAsync("ada@example.com", "Ada Lovelace");

        Assert.NotNull(result);
        Assert.Equal(existing.Id, result!.UserId);
        Assert.Equal(1, await harness.Db.Users.CountAsync());
        // The existing profile keeps its name rather than being overwritten by the provider.
        Assert.Equal("Ada", result.FullName);
    }

    [Fact]
    public async Task GoogleSignInWithoutAnEmailIsRejected()
    {
        using var harness = new TestHarness();

        var result = await harness.Auth.LoginWithGoogleAsync("   ", "Ada Lovelace");

        Assert.Null(result);
        Assert.Equal(0, await harness.Db.Users.CountAsync());
    }

    [Fact]
    public async Task GoogleSignInTruncatesNamesPastTheColumnLimit()
    {
        using var harness = new TestHarness();

        var result = await harness.Auth.LoginWithGoogleAsync("ada@example.com", new string('a', 250));

        Assert.NotNull(result);
        Assert.Equal(200, result!.FullName.Length);
    }

    [Fact]
    public async Task GoogleSignInFallsBackToTheEmailLocalPartWhenNoNameIsProvided()
    {
        using var harness = new TestHarness();

        var result = await harness.Auth.LoginWithGoogleAsync("ada@example.com", null);

        Assert.NotNull(result);
        Assert.Equal("ada", result!.FullName);
    }
}
