namespace manna_backend.Services;

public sealed class GoogleAuthSettings
{
    public const string SectionName = "Authentication:Google";
    public const string ExternalCookieScheme = "External";
    public const string CallbackPath = "/api/auth/google/callback";
    public const string CompletePath = "/api/auth/google/complete";

    public string? ClientId { get; init; }
    public string? ClientSecret { get; init; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
}
