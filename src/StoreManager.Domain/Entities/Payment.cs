namespace StoreManager.Domain.Entities;

/// <summary>
/// One payment attempt against an order, recorded by the payment gateway
/// abstraction (sandbox by default; a real gateway plugs in later).
/// </summary>
public class Payment
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public string Provider { get; set; } = "Sandbox";
    public string TransactionId { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public PaymentStatus Status { get; set; } = PaymentStatus.Authorized;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Order? Order { get; set; }
}
