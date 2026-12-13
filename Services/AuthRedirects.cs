namespace manna_backend.Services;

public static class AuthRedirects
{
    /// <summary>
    /// Only allows app-relative paths so links and callbacks cannot become open redirects.
    /// </summary>
    public static string NormalizeReturnUrl(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl)) return "/dashboard";
        if (!returnUrl.StartsWith('/') ||
            returnUrl.StartsWith("//", StringComparison.Ordinal) ||
            returnUrl.Contains('\\') ||
            returnUrl.Contains("://", StringComparison.Ordinal))
        {
            return "/dashboard";
        }

        return returnUrl;
    }
}
