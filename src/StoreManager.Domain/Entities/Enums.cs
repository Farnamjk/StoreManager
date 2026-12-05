namespace StoreManager.Domain.Entities;

public enum OrderStatus
{
    Pending,
    Paid,
    Shipped,
    Cancelled
}

public enum UserRole
{
    Admin,
    Customer
}

public enum CouponDiscountType
{
    Percent,
    FixedAmount
}

public enum PaymentStatus
{
    Unpaid,
    Authorized,
    Captured,
    Refunded,
    Failed
}
