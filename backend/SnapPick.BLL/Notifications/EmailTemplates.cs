using System.Net;
using System.Text;

namespace SnapPick.BLL.Notifications;

// Branded email layout (navy header, orange accents). Every value from users is HTML-encoded.
public class EmailTemplates(IConfiguration config)
{
    public string PublicUrl => (config["App:PublicUrl"] ?? "http://localhost:3000").TrimEnd('/');

    public string Html(NotificationMessage m)
    {
        static string E(string? s) => WebUtility.HtmlEncode(s ?? "");
        var b = new StringBuilder();
        b.Append("""
            <!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width"></head>
            <body style="margin:0;background:#f4f5f7;font-family:Segoe UI,Arial,sans-serif;color:#171a21">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:#f4f5f7;padding:24px 12px"><tr><td align="center">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:560px;background:#ffffff;border-radius:12px;overflow:hidden;border:1px solid #e4e7ec">
            <tr><td style="background:#14213D;padding:18px 24px;font-size:20px;font-weight:700;color:#ffffff">Snap<span style="color:#FF6B35">pick</span></td></tr>
            <tr><td style="padding:28px 24px 8px">
            """);
        b.Append($"<p style=\"margin:0 0 6px;font-size:15px\">Hello {E(m.To.Name)},</p>");
        b.Append($"<p style=\"margin:0 0 18px;font-size:15px;line-height:1.55\">{E(m.Text)}</p>");
        if (m.TrackingNumber is not null)
            b.Append($"<p style=\"margin:0 0 18px;font-size:13px;color:#667085\">Tracking number<br><b style=\"font-family:Consolas,monospace;font-size:18px;letter-spacing:.06em;color:#14213D\">{E(m.TrackingNumber)}</b></p>");
        if (m.PickupCode is not null)
            b.Append($"""
                <div style="margin:0 0 20px;padding:16px;border-radius:10px;background:#fff3ee;border:1px solid #ffd9c9;text-align:center">
                <div style="font-size:12px;color:#b54708;text-transform:uppercase;letter-spacing:.08em">Your pickup code</div>
                <div style="font-family:Consolas,monospace;font-size:30px;font-weight:700;letter-spacing:.3em;color:#14213D;margin-top:6px">{E(m.PickupCode)}</div>
                <div style="font-size:12.5px;color:#667085;margin-top:6px">Show this code at the pickup point. Don't share it with anyone else.</div>
                </div>
                """);
        if (m.ActionUrl is not null)
            b.Append($"<p style=\"margin:0 0 24px\"><a href=\"{E(m.ActionUrl)}\" style=\"display:inline-block;background:#FF6B35;color:#ffffff;text-decoration:none;font-weight:600;font-size:14px;padding:11px 20px;border-radius:8px\">{E(m.ActionLabel ?? "Open Snappick")}</a></p>");
        b.Append($"""
            </td></tr>
            <tr><td style="padding:16px 24px;border-top:1px solid #eaecf0;font-size:12px;color:#98a2b3">
            You're receiving this because a Snappick shipment involves you. <a href="{E(PublicUrl)}" style="color:#98a2b3">{E(PublicUrl.Replace("https://", "").Replace("http://", ""))}</a>
            </td></tr></table></td></tr></table></body></html>
            """);
        return b.ToString();
    }

    public string Text(NotificationMessage m)
    {
        var b = new StringBuilder();
        b.AppendLine($"Hello {m.To.Name},").AppendLine().AppendLine(m.Text).AppendLine();
        if (m.TrackingNumber is not null) b.AppendLine($"Tracking number: {m.TrackingNumber}");
        if (m.PickupCode is not null) b.AppendLine($"Your pickup code: {m.PickupCode} (show it at the pickup point)");
        if (m.ActionUrl is not null) b.AppendLine().AppendLine($"{m.ActionLabel ?? "Open Snappick"}: {m.ActionUrl}");
        b.AppendLine().AppendLine("Snappick");
        return b.ToString();
    }
}
