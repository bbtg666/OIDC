using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using OidcIdp.Domain.Interfaces;

namespace OidcIdp.Infrastructure.Services;

public class EmailService : IEmailService
{
    private readonly IConfiguration _configuration;

    public EmailService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public async Task SendEmailAsync(string toEmail, string subject, string htmlBody, CancellationToken ct = default)
    {
        var smtpSection = _configuration.GetSection("Smtp");

        var host = smtpSection["Host"] ?? throw new InvalidOperationException("SMTP Host is not configured.");
        var portStr = smtpSection["Port"] ?? "587";
        var port = int.TryParse(portStr, out var p) ? p : 587;
        var username = smtpSection["Username"] ?? string.Empty;
        var password = smtpSection["Password"] ?? string.Empty;
        var fromAddress = smtpSection["FromAddress"] ?? throw new InvalidOperationException("SMTP FromAddress is not configured.");
        var enableSslStr = smtpSection["EnableSsl"] ?? "true";
        var enableSsl = bool.TryParse(enableSslStr, out var ssl) && ssl;

        using var client = new SmtpClient(host, port)
        {
            Credentials = new NetworkCredential(username, password),
            EnableSsl = enableSsl
        };

        using var message = new MailMessage(fromAddress, toEmail, subject, htmlBody)
        {
            IsBodyHtml = true
        };

        try
        {
            await client.SendMailAsync(message, ct);
        }
        catch (SmtpException ex)
        {
            throw new InvalidOperationException($"Failed to send email to {toEmail}: {ex.Message}", ex);
        }
    }
}
