namespace StoreManager.Application.Interfaces;

/// <summary>
/// Sends email. When no SMTP host is configured the implementation only
/// logs the message (demo mode) — the flow stays fully demonstrable
/// without a mail account. Plug a real SMTP server in via
/// <c>Email:Smtp</c> in appsettings.json.
/// </summary>
public interface IEmailSender
{
    /// <summary>True when no SMTP server is configured (log-only mode).</summary>
    bool IsLogOnly { get; }

    Task SendAsync(string to, string subject, string body, CancellationToken ct = default);
}
