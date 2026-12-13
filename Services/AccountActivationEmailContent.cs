using System.Net;

namespace manna_backend.Services;

public static class AccountActivationEmailContent
{
    public static string Subject() => "Activate your ManNa account";

    public static string Text(AccountActivationEmailMessage message)
    {
        var expires = message.ExpiresAt.ToString("MMMM d, yyyy 'at' HH:mm");

        return $"""
            Hi {message.FullName},

            Confirm your email address to finish creating your ManNa account:

            {message.ActivationLink}

            This activation link expires on {expires} UTC.

            If you did not create a ManNa account, you can ignore this email.
            """;
    }

    public static string Html(AccountActivationEmailMessage message)
    {
        var fullName = WebUtility.HtmlEncode(message.FullName);
        var link = WebUtility.HtmlEncode(message.ActivationLink);
        var expires = WebUtility.HtmlEncode(message.ExpiresAt.ToString("MMMM d, yyyy 'at' HH:mm"));

        return $"""
            <div style="margin:0;padding:32px 16px;background:#f6f5f2;font-family:-apple-system,Segoe UI,Roboto,Helvetica,Arial,sans-serif;color:#1f2937;">
              <div style="max-width:520px;margin:0 auto;background:#ffffff;border-radius:14px;padding:32px;border:1px solid #e5e7eb;">
                <p style="margin:0 0 16px;font-size:15px;line-height:24px;">Hi {fullName},</p>
                <p style="margin:0 0 16px;font-size:15px;line-height:24px;">
                  Confirm your email address to finish creating your ManNa account.
                </p>
                <p style="margin:24px 0;">
                  <a href="{link}" style="display:inline-block;background:#166534;color:#ffffff;text-decoration:none;padding:12px 20px;border-radius:8px;font-size:15px;font-weight:600;">Activate account</a>
                </p>
                <p style="margin:0 0 8px;font-size:13px;line-height:20px;color:#6b7280;">This link expires on {expires} UTC.</p>
                <p style="margin:0;font-size:13px;line-height:20px;color:#6b7280;">If you did not create a ManNa account, you can ignore this email.</p>
              </div>
            </div>
            """;
    }
}
