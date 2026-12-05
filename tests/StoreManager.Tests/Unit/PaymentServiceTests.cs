using StoreManager.Application.DTOs;
using StoreManager.Application.Services;
using StoreManager.Domain.Entities;
using StoreManager.Infrastructure.Payments;

namespace StoreManager.Tests.Unit;

public class PaymentServiceTests
{
    private static async Task<(TestDbContext Db, Order Order)> SeedOrderAsync()
    {
        var db = new TestDbContext();
        var (_, headphones, _, customer) = TestSeed.Basic(db.Context);
        var orders = new OrderService(db.Context);
        var order = await orders.CreateAsync(new CreateOrderDto(customer.Id, new[]
        {
            new CreateOrderItemDto(headphones.Id, 1)
        }));
        return (db, await db.Context.Orders.FindAsync(order.Id) ?? throw new InvalidOperationException("seed order missing"));
    }

    [Fact]
    public async Task PayAsync_CapturesPaymentAndMarksOrderPaid()
    {
        var seeded = await SeedOrderAsync();
        using var db = seeded.Db;
        var order = seeded.Order;
        var service = new PaymentService(db.Context, new SandboxPaymentGateway());

        var paid = await service.PayAsync(order.Id);

        Assert.Equal("Paid", paid.Status);
        Assert.Equal("Captured", paid.PaymentStatus);
        Assert.Equal(100m, paid.TotalAmount);

        var payments = await service.ListForOrderAsync(order.Id);
        var payment = Assert.Single(payments);
        Assert.Equal("Sandbox", payment.Provider);
        Assert.StartsWith("sb-cap-", payment.TransactionId);
        Assert.Equal("Captured", payment.Status);
    }

    [Fact]
    public async Task PayAsync_AlreadyPaid_Throws()
    {
        var seeded = await SeedOrderAsync();
        using var db = seeded.Db;
        var order = seeded.Order;
        var service = new PaymentService(db.Context, new SandboxPaymentGateway());
        await service.PayAsync(order.Id);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PayAsync(order.Id));
    }

    [Fact]
    public async Task RefundAsync_RefundsAndCancelsOrder()
    {
        var seeded = await SeedOrderAsync();
        using var db = seeded.Db;
        var order = seeded.Order;
        var service = new PaymentService(db.Context, new SandboxPaymentGateway());
        await service.PayAsync(order.Id);

        var refunded = await service.RefundAsync(order.Id);

        Assert.Equal("Cancelled", refunded.Status);
        Assert.Equal("Refunded", refunded.PaymentStatus);

        var payments = await service.ListForOrderAsync(order.Id);
        Assert.Equal(2, payments.Count); // capture + refund
        Assert.Contains(payments, p => p.Status == "Refunded" && p.TransactionId.StartsWith("sb-ref-"));
    }

    [Fact]
    public async Task RefundAsync_UnpaidOrder_Throws()
    {
        var seeded = await SeedOrderAsync();
        using var db = seeded.Db;
        var order = seeded.Order;
        var service = new PaymentService(db.Context, new SandboxPaymentGateway());

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.RefundAsync(order.Id));
    }
}
