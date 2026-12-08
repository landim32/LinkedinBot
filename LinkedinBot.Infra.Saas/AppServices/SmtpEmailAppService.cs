using System.Net;
using System.Net.Mail;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>
/// Sends e-mail through SMTP. Without Email:SmtpHost configured (local development) nothing is sent:
/// a warning is logged and the body (which may contain one-time links) only at Debug level.
/// </summary>
public class SmtpEmailAppService : IEmailAppService
{
    private readonly EmailSettings _settings;
    private readonly ILogger<SmtpEmailAppService> _logger;

    public SmtpEmailAppService(IOptions<EmailSettings> settings, ILogger<SmtpEmailAppService> logger)
    {
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task SendAsync(string toAddress, string subject, string htmlBody, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_settings.SmtpHost))
        {
            _logger.LogWarning("Email:SmtpHost not configured; e-mail '{Subject}' to {To} was not sent.", subject, toAddress);
            _logger.LogDebug("Unsent e-mail body: {Body}", htmlBody);
            return;
        }

        using var message = new MailMessage
        {
            From = new MailAddress(_settings.FromAddress, _settings.FromName),
            Subject = subject,
            Body = htmlBody,
            IsBodyHtml = true
        };
        message.To.Add(toAddress);

        using var client = new SmtpClient(_settings.SmtpHost, _settings.SmtpPort)
        {
            EnableSsl = _settings.EnableSsl
        };
        if (!string.IsNullOrEmpty(_settings.Username))
            client.Credentials = new NetworkCredential(_settings.Username, _settings.Password);

        await client.SendMailAsync(message, cancellationToken);
        _logger.LogInformation("E-mail '{Subject}' sent to {To}.", subject, toAddress);
    }
}
