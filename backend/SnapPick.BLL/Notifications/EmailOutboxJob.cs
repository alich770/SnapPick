using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using MimeKit;
using SnapPick.Common.Entities;
using SnapPick.DAL;

namespace SnapPick.BLL.Notifications;

// SMTP settings (appsettings "Email" section or Email__* environment variables).
public class EmailOptions
{
    public bool Enabled { get; set; } = true;
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public string User { get; set; } = "";
    public string Password { get; set; } = "";
    // Auto: TLS when the server offers it. Use SslOnConnect for port 465, None for a local test server.
    public string Security { get; set; } = "Auto";
    public string FromAddress { get; set; } = "no-reply@snappick.local";
    public string FromName { get; set; } = "Snappick";
}

public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct);
}

public sealed class SmtpEmailSender(EmailOptions options) : IEmailSender
{
    public async Task SendAsync(EmailMessage m, CancellationToken ct)
    {
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(options.FromName, options.FromAddress));
        mime.To.Add(new MailboxAddress(m.ToName, m.ToAddress));
        mime.Subject = m.Subject;
        mime.Body = new BodyBuilder { HtmlBody = m.HtmlBody, TextBody = m.TextBody }.ToMessageBody();

        using var client = new SmtpClient();
        var security = options.Security switch
        {
            "None" => SecureSocketOptions.None,
            "SslOnConnect" => SecureSocketOptions.SslOnConnect,
            "StartTls" => SecureSocketOptions.StartTls,
            _ => SecureSocketOptions.Auto,
        };
        await client.ConnectAsync(options.Host, options.Port, security, ct);
        if (!string.IsNullOrEmpty(options.User)) await client.AuthenticateAsync(options.User, options.Password, ct);
        await client.SendAsync(mime, ct);
        await client.DisconnectAsync(true, ct);
    }
}

/// <summary>
/// Sends pending outbox emails every few seconds. Failures are retried with growing delays and logged;
/// after 6 attempts a message is marked Failed so it can be inspected.
/// </summary>
public class EmailOutboxJob(IServiceScopeFactory scopes, EmailOptions options, ILogger<EmailOutboxJob> logger) : BackgroundService
{
    private const int MaxAttempts = 6;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled || string.IsNullOrWhiteSpace(options.Host))
        {
            logger.LogWarning("Email sending is off (Email:Enabled is false or Email:Host is empty). Emails stay in the outbox.");
            return;
        }
        logger.LogInformation("Email outbox: sending through {Host}:{Port}", options.Host, options.Port);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        do
        {
            try { await SendPending(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogError(ex, "Email outbox run failed"); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task<int> SendPending(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        var now = DateTime.UtcNow;
        var batch = await db.EmailMessages
            .Where(m => m.Status == EmailStatus.Pending && m.NextAttemptAt <= now)
            .OrderBy(m => m.EmailMessageId).Take(20).ToListAsync(ct);

        var sent = 0;
        foreach (var m in batch)
        {
            m.Attempts++;
            try
            {
                await sender.SendAsync(m, ct);
                m.Status = EmailStatus.Sent;
                m.SentAt = DateTime.UtcNow;
                m.LastError = null;
                sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                m.LastError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                m.Status = m.Attempts >= MaxAttempts ? EmailStatus.Failed : EmailStatus.Pending;
                m.NextAttemptAt = DateTime.UtcNow.AddSeconds(30 * Math.Pow(2, m.Attempts - 1));
                logger.LogWarning("Email {Id} failed (attempt {Attempt}): {Error}", m.EmailMessageId, m.Attempts, m.LastError);
            }
        }
        if (batch.Count > 0) await db.SaveChangesAsync(ct);
        if (sent > 0) logger.LogInformation("Email outbox: sent {Count} email(s)", sent);
        return sent;
    }
}
