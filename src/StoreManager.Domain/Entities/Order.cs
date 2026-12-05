namespace StoreManager.Domain.Entities;

public class Order
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public DateTime OrderDate { get; set; } = DateTime.UtcNow;
    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public decimal TotalAmount { get; set; }

    /// <summary>Discount applied by a coupon (0 when no coupon was used).</summary>
    public decimal DiscountAmount { get; set; }
    public string? CouponCode { get; set; }

    /// <summary>Payment state, driven by the payment gateway (sandbox by default).</summary>
    public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Unpaid;

    /// <summary>Optimistic-concurrency token: fresh random value per entity, regenerated on every update by AppDbContext.</summary>
    public byte[] RowVersion { get; set; } = Guid.NewGuid().ToByteArray()[..8];

    public Customer? Customer { get; set; }
    public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();
}
