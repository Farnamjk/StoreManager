using StoreManager.Application.Interfaces;

namespace StoreManager.Infrastructure.Payments;

/// <summary>
/// Demo payment gateway: simulates authorize / capture / refund with
/// generated transaction ids and always succeeds (for non-positive amounts
/// it fails, like a real gateway would). A real provider (ZarinPal,
/// Stripe, ...) implements <see cref="IPaymentGateway"/> the same way and
/// is swapped in via configuration — no service code changes.
/// </summary>
public sealed class SandboxPaymentGateway : IPaymentGateway
{
    public string ProviderName => "Sandbox";

    public Task<GatewayResult> AuthorizeAsync(decimal amount, CancellationToken ct = default)
    {
        if (amount <= 0)
            return Task.FromResult(new GatewayResult(false, string.Empty, "Amount must be greater than zero."));
        return Task.FromResult(new GatewayResult(true, $"sb-auth-{Guid.NewGuid():N}"));
    }

    public Task<GatewayResult> CaptureAsync(string authorizationTransactionId, decimal amount, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(authorizationTransactionId) || !authorizationTransactionId.StartsWith("sb-auth-", StringComparison.Ordinal))
            return Task.FromResult(new GatewayResult(false, string.Empty, "Unknown authorization transaction."));
        if (amount <= 0)
            return Task.FromResult(new GatewayResult(false, string.Empty, "Amount must be greater than zero."));
        return Task.FromResult(new GatewayResult(true, $"sb-cap-{Guid.NewGuid():N}"));
    }

    public Task<GatewayResult> RefundAsync(string captureTransactionId, decimal amount, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(captureTransactionId) || !captureTransactionId.StartsWith("sb-cap-", StringComparison.Ordinal))
            return Task.FromResult(new GatewayResult(false, string.Empty, "Unknown capture transaction."));
        if (amount <= 0)
            return Task.FromResult(new GatewayResult(false, string.Empty, "Amount must be greater than zero."));
        return Task.FromResult(new GatewayResult(true, $"sb-ref-{Guid.NewGuid():N}"));
    }
}
