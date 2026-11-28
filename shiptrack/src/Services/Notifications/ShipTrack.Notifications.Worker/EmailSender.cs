using System.Net.Mail;
using Microsoft.Extensions.Options;

namespace ShipTrack.Notifications.Worker;

public sealed class SmtpOptions
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 1025;
    public string From { get; set; } = "ShipTrack <no-reply@shiptrack.local>";
    public bool EnableSsl { get; set; }
}

public sealed record EmailMessage(string To, string Subject, string HtmlBody);

public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct);
}

/// <summary>
/// Plain SMTP. Locally it targets Mailpit (http://localhost:8025 shows the inbox);
/// in Azure swap the host for Azure Communication Services' SMTP relay or SendGrid.
/// </summary>
public sealed class SmtpEmailSender(IOptions<SmtpOptions> options, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        var o = options.Value;
        using var client = new SmtpClient(o.Host, o.Port) { EnableSsl = o.EnableSsl };
        using var mail = new MailMessage
        {
            From = new MailAddress(o.From),
            Subject = message.Subject,
            Body = message.HtmlBody,
            IsBodyHtml = true,
        };
        mail.To.Add(message.To);

        await client.SendMailAsync(mail, ct);
        logger.LogInformation("Email '{Subject}' sent to {To}", message.Subject, message.To);
    }
}
