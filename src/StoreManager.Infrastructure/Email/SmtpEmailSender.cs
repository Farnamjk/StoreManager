using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using StoreManager.Application.Interfaces;

namespace StoreManager.Infrastructure.Email;

/// <summary>
/// Sends mail through a configured SMTP server. When <c>Email:Smtp:Host</c>
/// is empty (the default) nothing leaves the machine: the full message is
/// written to the Serilog log instead, so the verification / password-reset
/// flows stay demonstrable with no mail account. Configure a real server in
/// appsettings.json (or Email__Smtp__Host env vars) to send for real.
/// </summary>
public sealed class SmtpEmailSender : IEmailSender
{
    private readonly string? _host;
    private readonly int _port;
    private readonly string? _username;
    private readonly string? _password;
    private readonly string _from;
    private readonly bool _enableSsl;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(IConfiguration configuration, ILogger<SmtpEmailSender> logger)
    {
        var smtp = configuration.GetSection("Email:Smtp");
        _host = smtp["Host"];
        _port = int.TryParse(smtp["Port"], out var port) ? port : 587;
        _username = smtp["Username"];
        _password = smtp["Password"];
        _from = smtp["From"] ?? "noreply@storemanager.local";
        _enableSsl = bool.TryParse(smtp["EnableSsl"], out var ssl) ? ssl : true;
        _logger = logger;
    }

    public bool IsLogOnly => string.IsNullOrWhiteSpace(_host);

    public async Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        if (IsLogOnly)
        {
            _logger.LogInformation(
                "EMAIL (log-only mode — no SMTP configured)\nTo: {To}\nSubject: {Subject}\n\n{Body}",
                to, subject, body);
            return;
        }

        using var client = new SmtpClient(_host, _port)
        {
            EnableSsl = _enableSsl,
            Credentials = string.IsNullOrWhiteSpace(_username)
                ? CredentialCache.DefaultNetworkCredentials
                : new NetworkCredential(_username, _password)
        };
        using var message = new MailMessage(_from, to, subject, body);
        await client.SendMailAsync(message, ct);
    }
}
