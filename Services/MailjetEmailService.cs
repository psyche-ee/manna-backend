using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace manna_backend.Services;

/// <summary>
/// Sends transactional email through the Mailjet v3.1 Send API. Every request authenticates with
/// the API key and secret key, and the sender must be a verified Mailjet sender address.
/// </summary>
public sealed class MailjetEmailService : IEmailService
{
    public const string HttpClientName = "Mailjet";
    private const string SendEndpoint = "v3.1/send";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly EmailSettings _settings;
    private readonly ILogger<MailjetEmailService> _logger;

    public MailjetEmailService(
        IHttpClientFactory httpClientFactory,
        IOptions<EmailSettings> settings,
        ILogger<MailjetEmailService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _settings = settings.Value;
        _logger = logger;
    }

    public Task<EmailDeliveryResult> SendInvitationAsync(
        InvitationEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        return SendAsync(
            message.ToEmail,
            InvitationEmailContent.Subject(message),
            InvitationEmailContent.Text(message),
            InvitationEmailContent.Html(message),
            "invitation",
            cancellationToken);
    }

    public Task<EmailDeliveryResult> SendAccountActivationAsync(
        AccountActivationEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        return SendAsync(
            message.ToEmail,
            AccountActivationEmailContent.Subject(),
            AccountActivationEmailContent.Text(message),
            AccountActivationEmailContent.Html(message),
            "activation",
            cancellationToken);
    }

    public Task<EmailDeliveryResult> SendPasswordResetAsync(
        PasswordResetEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        return SendAsync(
            message.ToEmail,
            PasswordResetEmailContent.Subject(),
            PasswordResetEmailContent.Text(message),
            PasswordResetEmailContent.Html(message),
            "password reset",
            cancellationToken);
    }

    public Task<EmailDeliveryResult> SendPasswordChangedAsync(
        PasswordChangedEmailMessage message,
        CancellationToken cancellationToken = default)
    {
        return SendAsync(
            message.ToEmail,
            PasswordChangedEmailContent.Subject(),
            PasswordChangedEmailContent.Text(message),
            PasswordChangedEmailContent.Html(message),
            "password changed",
            cancellationToken);
    }

    private async Task<EmailDeliveryResult> SendAsync(
        string toEmail,
        string subject,
        string textPart,
        string htmlPart,
        string kind,
        CancellationToken cancellationToken)
    {
        using var request = BuildRequest(toEmail, subject, textPart, htmlPart);

        try
        {
            var client = _httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError(
                    "Mailjet rejected the {Kind} email to {Email} with HTTP {Status}: {Body}",
                    kind,
                    toEmail,
                    (int)response.StatusCode,
                    body);

                return new EmailDeliveryResult(
                    false,
                    $"Mailjet rejected the message (HTTP {(int)response.StatusCode}). Check the API credentials and the verified sender address.");
            }

            if (!TryReadMessageId(body, out var messageId))
            {
                _logger.LogWarning(
                    "Mailjet returned an unexpected response for the {Kind} email to {Email}: {Body}",
                    kind,
                    toEmail,
                    body);
            }

            _logger.LogInformation(
                "Mailjet accepted the {Kind} email for {Email} (message id {MessageId}).",
                kind,
                toEmail,
                messageId);

            return new EmailDeliveryResult(
                true,
                BuildDeliveryMessage(kind, toEmail, messageId));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            _logger.LogError(exception, "Mailjet request failed for the {Kind} email to {Email}.", kind, toEmail);
            return new EmailDeliveryResult(
                false,
                "The email provider could not be reached. Try again later.");
        }
    }

    private HttpRequestMessage BuildRequest(
        string toEmail,
        string subject,
        string textPart,
        string htmlPart)
    {
        var credentials = Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"{_settings.Mailjet.ApiKey}:{_settings.Mailjet.SecretKey}"));

        var request = new HttpRequestMessage(HttpMethod.Post, SendEndpoint)
        {
            Content = JsonContent.Create(new MailjetSendRequest(
            [
                new MailjetMessage(
                    new MailjetContact(_settings.FromEmail!, _settings.FromName),
                    [new MailjetContact(toEmail, toEmail)],
                    subject,
                    textPart,
                    htmlPart)
            ]))
        };

        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    private static string BuildDeliveryMessage(string kind, string toEmail, long? messageId)
    {
        var label = kind.Length > 0
            ? char.ToUpperInvariant(kind[0]) + kind[1..]
            : "Email";

        return messageId is null
            ? $"{label} email sent to {toEmail}."
            : $"{label} email sent to {toEmail} (Mailjet message {messageId}).";
    }

    private static bool TryReadMessageId(string body, out long? messageId)
    {
        messageId = null;

        try
        {
            using var document = JsonDocument.Parse(body);
            if (!document.RootElement.TryGetProperty("Messages", out var messages) ||
                messages.ValueKind != JsonValueKind.Array ||
                messages.GetArrayLength() == 0)
            {
                return false;
            }

            var first = messages[0];
            if (!first.TryGetProperty("To", out var recipients) ||
                recipients.ValueKind != JsonValueKind.Array ||
                recipients.GetArrayLength() == 0)
            {
                return false;
            }

            if (recipients[0].TryGetProperty("MessageID", out var id) && id.TryGetInt64(out var parsed))
            {
                messageId = parsed;
                return true;
            }
        }
        catch (JsonException)
        {
            // The caller logs the raw body when the response cannot be read.
        }

        return false;
    }

    private sealed record MailjetSendRequest(
        [property: JsonPropertyName("Messages")] IReadOnlyList<MailjetMessage> Messages);

    private sealed record MailjetMessage(
        [property: JsonPropertyName("From")] MailjetContact From,
        [property: JsonPropertyName("To")] IReadOnlyList<MailjetContact> To,
        [property: JsonPropertyName("Subject")] string Subject,
        [property: JsonPropertyName("TextPart")] string TextPart,
        [property: JsonPropertyName("HTMLPart")] string HtmlPart);

    private sealed record MailjetContact(
        [property: JsonPropertyName("Email")] string Email,
        [property: JsonPropertyName("Name")] string Name);
}
