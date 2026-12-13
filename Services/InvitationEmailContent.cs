using System.Net;

namespace manna_backend.Services;

public static class InvitationEmailContent
{
    public static string Subject(InvitationEmailMessage message) =>
        $"You're invited to join {message.ProjectName} on ManNa";

    public static string Text(InvitationEmailMessage message)
    {
        var expires = message.ExpiresAt.ToString("MMMM d, yyyy 'at' HH:mm");
        var role = message.Role.ToString();

        return $"""
            Hi,

            {message.InviterName} invited you to join {message.ProjectName} as a {role} on ManNa.

            Accept the invitation:
            {message.InvitationLink}

            This invitation expires on {expires} UTC.

            If you were not expecting this invitation, you can ignore this email.
            """;
    }

    public static string Html(InvitationEmailMessage message)
    {
        var project = WebUtility.HtmlEncode(message.ProjectName);
        var inviter = WebUtility.HtmlEncode(message.InviterName);
        var role = WebUtility.HtmlEncode(message.Role.ToString());
        var link = WebUtility.HtmlEncode(message.InvitationLink);
        var expires = WebUtility.HtmlEncode(message.ExpiresAt.ToString("MMMM d, yyyy 'at' HH:mm"));

        return $"""
            <div style="margin:0;padding:32px 16px;background:#f6f5f2;font-family:-apple-system,Segoe UI,Roboto,Helvetica,Arial,sans-serif;color:#1f2937;">
              <div style="max-width:520px;margin:0 auto;background:#ffffff;border-radius:14px;padding:32px;border:1px solid #e5e7eb;">
                <p style="margin:0 0 16px;font-size:15px;line-height:24px;">Hi,</p>
                <p style="margin:0 0 16px;font-size:15px;line-height:24px;">
                  <strong>{inviter}</strong> invited you to join <strong>{project}</strong> as a
                  <strong>{role}</strong> on ManNa.
                </p>
                <p style="margin:24px 0;">
                  <a href="{link}" style="display:inline-block;background:#166534;color:#ffffff;text-decoration:none;padding:12px 20px;border-radius:8px;font-size:15px;font-weight:600;">Accept invitation</a>
                </p>
                <p style="margin:0 0 8px;font-size:13px;line-height:20px;color:#6b7280;">This invitation expires on {expires} UTC.</p>
                <p style="margin:0;font-size:13px;line-height:20px;color:#6b7280;">If you were not expecting this invitation, you can ignore this email.</p>
              </div>
            </div>
            """;
    }
}
