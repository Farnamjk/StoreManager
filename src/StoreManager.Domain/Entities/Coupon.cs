namespace StoreManager.Domain.Entities;

/// <summary>
/// A discount coupon. Percent = a percentage of the order subtotal,
/// FixedAmount = a flat amount off (never more than the subtotal).
/// </summary>
public class Coupon
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty; // e.g. WELCOME10 (case-insensitive)
    public CouponDiscountType DiscountType { get; set; } = CouponDiscountType.Percent;
    public decimal DiscountValue { get; set; }
    public decimal MinOrderTotal { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public int? UsageLimit { get; set; } // null = unlimited
    public int TimesUsed { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public bool IsExpired => ExpiresAt is not null && DateTime.UtcNow >= ExpiresAt.Value;
    public bool IsExhausted => UsageLimit is not null && TimesUsed >= UsageLimit.Value;
    public bool IsUsable => IsActive && !IsExpired && !IsExhausted;
}
