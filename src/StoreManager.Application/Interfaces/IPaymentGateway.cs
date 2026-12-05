namespace StoreManager.Application.Interfaces;

/// <summary>
/// Payment gateway abstraction. The sandbox provider always succeeds
/// (demo); a real gateway (ZarinPal, Stripe, ...) implements this same
/// interface and is swapped in via configuration — no service code changes.
/// </summary>
public interface IPaymentGateway
{
    /// <summary>Human-readable provider name, e.g. "Sandbox".</summary>
    string ProviderName { get; }

    Task<GatewayResult> AuthorizeAsync(decimal amount, CancellationToken ct = default);
    Task<GatewayResult> CaptureAsync(string authorizationTransactionId, decimal amount, CancellationToken ct = default);
    Task<GatewayResult> RefundAsync(string captureTransactionId, decimal amount, CancellationToken ct = default);
}

/// <summary>One gateway call outcome. Success carries the transaction id to store.</summary>
public record GatewayResult(bool Success, string TransactionId, string? ErrorMessage = null);
