using System.Net;

namespace manna_backend.Services;

public static class PasswordChangedEmailContent
{
    public static string Subject() => "Your ManNa password was changed";

    public static string Text(PasswordChangedEmailMessage message)
    {
        var changed = message.ChangedAt.ToString("MMMM d, yyyy 'at' HH:mm");

        return $"""
            Hi {message.FullName},

            The password for your ManNa account was changed on {changed} UTC.

            If you made this change, no further action is needed.

            If you did not change your password, reset it immediately:
            {message.AccountSecurityUrl}
            """;
    }

    public static string Html(PasswordChangedEmailMessage message)
    {
        var fullName = WebUtility.HtmlEncode(message.FullName);
        var changed = WebUtility.HtmlEncode(message.ChangedAt.ToString("MMMM d, yyyy 'at' HH:mm"));
        var link = WebUtility.HtmlEncode(message.AccountSecurityUrl);

        return $"""
            <div style="margin:0;padding:32px 16px;background:#f6f5f2;font-family:-apple-system,Segoe UI,Roboto,Helvetica,Arial,sans-serif;color:#1f2937;">
              <div style="max-width:520px;margin:0 auto;background:#ffffff;border-radius:14px;padding:32px;border:1px solid #e5e7eb;">
                <p style="margin:0 0 16px;font-size:15px;line-height:24px;">Hi {fullName},</p>
                <p style="margin:0 0 16px;font-size:15px;line-height:24px;">
                  The password for your ManNa account was changed on <strong>{changed} UTC</strong>.
                </p>
                <p style="margin:0 0 16px;font-size:15px;line-height:24px;">If you made this change, no further action is needed.</p>
                <p style="margin:0 0 8px;font-size:15px;line-height:24px;">If you did not change your password, reset it immediately:</p>
                <p style="margin:24px 0;">
                  <a href="{link}" style="display:inline-block;background:#b91c1c;color:#ffffff;text-decoration:none;padding:12px 20px;border-radius:8px;font-size:15px;font-weight:600;">Reset password</a>
                </p>
                <p style="margin:0;font-size:13px;line-height:20px;color:#6b7280;">If the button does not work, open {link}</p>
              </div>
            </div>
            """;
    }
}
