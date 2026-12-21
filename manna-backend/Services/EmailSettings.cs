namespace manna_backend.Services;

public sealed class EmailSettings
{
    public const string SectionName = "Email";

    public string? Provider { get; init; }
    public string? FromEmail { get; init; }
    public string FromName { get; init; } = "ManNa";
    public string? OutboxPath { get; init; }
    public MailjetSettings Mailjet { get; init; } = new();

    /// <summary>
    /// Mailjet is used when it is selected (or no provider is named) and has every value it
    /// needs. Otherwise the development outbox stays active so local runs never fail.
    /// </summary>
    public bool UsesMailjet =>
        (string.IsNullOrWhiteSpace(Provider) ||
         string.Equals(Provider, "Mailjet", StringComparison.OrdinalIgnoreCase)) &&
        Mailjet.IsConfigured &&
        !string.IsNullOrWhiteSpace(FromEmail);
}

public sealed class MailjetSettings
{
    public string? ApiKey { get; init; }
    public string? SecretKey { get; init; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(SecretKey);
}
