using System.Collections.Concurrent;
using System.Net;
using System.Net.Mail;

namespace CampusConnect.Api.Services;

/// <summary>
/// Email delivery service with optional SMTP configuration (SMTP_HOST, SMTP_PORT, SMTP_USER,
/// SMTP_PASS, SMTP_FROM). When SMTP is not configured, logs emails and keeps a bounded in-memory
/// dev/demo outbox so university verification & password-reset flows remain demonstrable.
/// </summary>
public sealed class EmailService
{
    private readonly ILogger<EmailService> _logger;
    private readonly string? _smtpHost;
    private readonly int _smtpPort;
    private readonly string? _smtpUser;
    private readonly string? _smtpPass;
    private readonly string _fromAddress;
    private readonly ConcurrentQueue<SentEmailRecord> _outbox = new();

    public EmailService(ILogger<EmailService> logger)
    {
        _logger = logger;
        _smtpHost = Environment.GetEnvironmentVariable("SMTP_HOST");
        _smtpPort = int.TryParse(Environment.GetEnvironmentVariable("SMTP_PORT"), out var port) && port > 0 ? port : 587;
        _smtpUser = Environment.GetEnvironmentVariable("SMTP_USER");
        _smtpPass = Environment.GetEnvironmentVariable("SMTP_PASS");
        _fromAddress = Environment.GetEnvironmentVariable("SMTP_FROM") ?? "no-reply@campusconnect.pu.edu.pk";
    }

    public bool IsSmtpConfigured => !string.IsNullOrWhiteSpace(_smtpHost);

    public async Task<bool> SendEmailAsync(string toEmail, string subject, string htmlBody, string plainPreview)
    {
        var record = new SentEmailRecord(toEmail, subject, plainPreview, DateTime.UtcNow.ToString("O"), IsSmtpConfigured);
        _outbox.Enqueue(record);
        while (_outbox.Count > 50) _outbox.TryDequeue(out _);

        if (!IsSmtpConfigured)
        {
            _logger.LogInformation("[EmailService:DevOutbox] To={To} Subject={Subject} Preview={Preview}", toEmail, subject, plainPreview);
            return false;
        }

        try
        {
            using var client = new SmtpClient(_smtpHost, _smtpPort)
            {
                EnableSsl = true,
                Timeout = 10_000
            };
            if (!string.IsNullOrWhiteSpace(_smtpUser) && !string.IsNullOrWhiteSpace(_smtpPass))
            {
                client.Credentials = new NetworkCredential(_smtpUser, _smtpPass);
            }

            using var message = new MailMessage(_fromAddress, toEmail, subject, htmlBody)
            {
                IsBodyHtml = true
            };
            await client.SendMailAsync(message);
            _logger.LogInformation("[EmailService:SMTP] Sent email to {To} ({Subject})", toEmail, subject);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[EmailService:SMTP] Failed to send email to {To}; falling back to log preview.", toEmail);
            return false;
        }
    }

    public IReadOnlyList<SentEmailRecord> GetRecentOutbox() => _outbox.Reverse().Take(20).ToList();

    public sealed record SentEmailRecord(string To, string Subject, string Preview, string SentAt, bool SentViaSmtp);
}
