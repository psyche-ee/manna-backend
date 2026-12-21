using System.Net;
using System.Text;
using System.Text.Json;
using manna_backend.Enums;
using manna_backend.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace manna_backend.Tests;

public class EmailDeliveryTests
{
    [Fact]
    public async Task SendsInvitationThroughMailjet()
    {
        HttpRequestMessage? captured = null;
        var payload = string.Empty;

        var handler = new StubHandler(async request =>
        {
            captured = request;
            payload = await request.Content!.ReadAsStringAsync();
            return Json(
                HttpStatusCode.OK,
                """{"Messages":[{"Status":"success","To":[{"Email":"ada@example.com","MessageID":42}]}]}""");
        });

        var result = await CreateService(handler).SendInvitationAsync(Message());

        Assert.True(result.Sent);
        Assert.Contains("42", result.Message);

        Assert.Equal(HttpMethod.Post, captured!.Method);
        Assert.Equal("https://api.mailjet.com/v3.1/send", captured.RequestUri!.ToString());
        Assert.Equal("Basic", captured.Headers.Authorization!.Scheme);
        Assert.Equal(
            Convert.ToBase64String(Encoding.UTF8.GetBytes("api-key:secret-key")),
            captured.Headers.Authorization.Parameter);

        using var document = JsonDocument.Parse(payload);
        var sent = document.RootElement.GetProperty("Messages")[0];

        Assert.Equal("no-reply@manna.test", sent.GetProperty("From").GetProperty("Email").GetString());
        Assert.Equal("ManNa", sent.GetProperty("From").GetProperty("Name").GetString());
        Assert.Equal("ada@example.com", sent.GetProperty("To")[0].GetProperty("Email").GetString());
        Assert.Equal("You're invited to join Apollo on ManNa", sent.GetProperty("Subject").GetString());
        Assert.Contains(
            "https://app.example.com/invitations/accept?token=abc",
            sent.GetProperty("HTMLPart").GetString()!);
        Assert.Contains(
            "https://app.example.com/invitations/accept?token=abc",
            sent.GetProperty("TextPart").GetString()!);
    }

    [Fact]
    public async Task SendsAccountActivationThroughMailjet()
    {
        var payload = string.Empty;
        var handler = new StubHandler(async request =>
        {
            payload = await request.Content!.ReadAsStringAsync();
            return Json(
                HttpStatusCode.OK,
                """{"Messages":[{"Status":"success","To":[{"Email":"ada@example.com","MessageID":43}]}]}""");
        });

        var result = await CreateService(handler).SendAccountActivationAsync(
            new AccountActivationEmailMessage(
                "ada@example.com",
                "Ada Lovelace",
                "https://app.example.com/activate?token=activation-token",
                new DateTime(2026, 12, 20, 9, 30, 0, DateTimeKind.Utc)));

        Assert.True(result.Sent);
        Assert.Contains("Activation email sent", result.Message);
        Assert.Contains("43", result.Message);

        using var document = JsonDocument.Parse(payload);
        var sent = document.RootElement.GetProperty("Messages")[0];

        Assert.Equal("Activate your ManNa account", sent.GetProperty("Subject").GetString());
        Assert.Contains(
            "https://app.example.com/activate?token=activation-token",
            sent.GetProperty("HTMLPart").GetString()!);
        Assert.Contains(
            "https://app.example.com/activate?token=activation-token",
            sent.GetProperty("TextPart").GetString()!);
    }

    [Fact]
    public async Task SendsPasswordResetThroughMailjet()
    {
        var payload = string.Empty;
        var handler = new StubHandler(async request =>
        {
            payload = await request.Content!.ReadAsStringAsync();
            return Json(
                HttpStatusCode.OK,
                """{"Messages":[{"Status":"success","To":[{"Email":"ada@example.com","MessageID":44}]}]}""");
        });

        var result = await CreateService(handler).SendPasswordResetAsync(
            new PasswordResetEmailMessage(
                "ada@example.com",
                "Ada Lovelace",
                "https://app.example.com/reset-password?token=reset-token",
                new DateTime(2026, 12, 20, 9, 30, 0, DateTimeKind.Utc)));

        Assert.True(result.Sent);
        Assert.Contains("Password reset email sent", result.Message);
        Assert.Contains("44", result.Message);

        using var document = JsonDocument.Parse(payload);
        var sent = document.RootElement.GetProperty("Messages")[0];

        Assert.Equal("Reset your ManNa password", sent.GetProperty("Subject").GetString());
        Assert.Contains(
            "https://app.example.com/reset-password?token=reset-token",
            sent.GetProperty("HTMLPart").GetString()!);
        Assert.Contains(
            "https://app.example.com/reset-password?token=reset-token",
            sent.GetProperty("TextPart").GetString()!);
    }

    [Fact]
    public async Task SendsPasswordChangedNotificationThroughMailjet()
    {
        var payload = string.Empty;
        var handler = new StubHandler(async request =>
        {
            payload = await request.Content!.ReadAsStringAsync();
            return Json(
                HttpStatusCode.OK,
                """{"Messages":[{"Status":"success","To":[{"Email":"ada@example.com","MessageID":45}]}]}""");
        });

        var result = await CreateService(handler).SendPasswordChangedAsync(
            new PasswordChangedEmailMessage(
                "ada@example.com",
                "Ada Lovelace",
                new DateTime(2026, 12, 20, 9, 30, 0, DateTimeKind.Utc),
                "https://app.example.com/forgot-password"));

        Assert.True(result.Sent);
        Assert.Contains("Password changed email sent", result.Message);

        using var document = JsonDocument.Parse(payload);
        var sent = document.RootElement.GetProperty("Messages")[0];

        Assert.Equal("Your ManNa password was changed", sent.GetProperty("Subject").GetString());
        Assert.Contains(
            "https://app.example.com/forgot-password",
            sent.GetProperty("HTMLPart").GetString()!);
    }

    [Fact]
    public async Task EscapesUserControlledValuesInTheHtmlBody()
    {
        var payload = string.Empty;
        var handler = new StubHandler(async request =>
        {
            payload = await request.Content!.ReadAsStringAsync();
            return Json(HttpStatusCode.OK, """{"Messages":[]}""");
        });

        var message = Message() with { ProjectName = "Apollo <script>alert(1)</script>" };

        await CreateService(handler).SendInvitationAsync(message);

        using var document = JsonDocument.Parse(payload);
        var html = document.RootElement.GetProperty("Messages")[0].GetProperty("HTMLPart").GetString();

        Assert.Contains("&lt;script&gt;", html);
        Assert.DoesNotContain("<script>", html);
    }

    [Fact]
    public async Task ReportsProviderRejection()
    {
        var handler = new StubHandler(_ => Task.FromResult(
            Json(HttpStatusCode.Unauthorized, """{"ErrorMessage":"bad credentials"}""")));

        var result = await CreateService(handler).SendInvitationAsync(Message());

        Assert.False(result.Sent);
        Assert.Contains("401", result.Message);
    }

    [Fact]
    public async Task ReportsNetworkFailureWithoutThrowing()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException("offline"));

        var result = await CreateService(handler).SendInvitationAsync(Message());

        Assert.False(result.Sent);
        Assert.Contains("could not be reached", result.Message);
    }

    private static MailjetEmailService CreateService(StubHandler handler)
    {
        var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.mailjet.com/") };
        var factory = new StubHttpClientFactory(client);

        var settings = new EmailSettings
        {
            Provider = "Mailjet",
            FromEmail = "no-reply@manna.test",
            FromName = "ManNa",
            Mailjet = new MailjetSettings
            {
                ApiKey = "api-key",
                SecretKey = "secret-key"
            }
        };

        return new MailjetEmailService(
            factory,
            Options.Create(settings),
            NullLogger<MailjetEmailService>.Instance);
    }

    private static InvitationEmailMessage Message() => new(
        "ada@example.com",
        "Apollo",
        ProjectRole.Member,
        "Grace Hopper",
        "https://app.example.com/invitations/accept?token=abc",
        new DateTime(2026, 12, 20, 9, 30, 0, DateTimeKind.Utc));

    private static HttpResponseMessage Json(HttpStatusCode status, string body) => new(status)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return responder(request);
        }
    }

    private sealed class StubHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }
}
