using Microsoft.EntityFrameworkCore;
using StoreManager.Application.Common;
using StoreManager.Application.DTOs;
using StoreManager.Application.Services;
using StoreManager.Domain.Entities;

namespace StoreManager.Tests.Unit;

public class OrderServiceTests
{
    [Fact]
    public async Task CreateAsync_ComputesTotalAndDecrementsStock()
    {
        using var db = new TestDbContext();
        var (_, headphones, keyboard, customer) = TestSeed.Basic(db.Context);
        var service = new OrderService(db.Context);

        var order = await service.CreateAsync(new CreateOrderDto(customer.Id, new[]
        {
            new CreateOrderItemDto(headphones.Id, 2),
            new CreateOrderItemDto(keyboard.Id, 1)
        }));

        Assert.Equal(250m, order.TotalAmount); // 2*100 + 1*50
        Assert.Equal(OrderStatus.Pending.ToString(), order.Status);
        var after = await db.Context.Products.FindAsync(headphones.Id);
        Assert.Equal(8, after!.StockQuantity);
        var afterKeyboard = await db.Context.Products.FindAsync(keyboard.Id);
        Assert.Equal(4, afterKeyboard!.StockQuantity);
    }

    [Fact]
    public async Task CreateAsync_InsufficientStock_ThrowsAndKeepsStock()
    {
        using var db = new TestDbContext();
        var (_, headphones, _, customer) = TestSeed.Basic(db.Context);
        var service = new OrderService(db.Context);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateAsync(new CreateOrderDto(customer.Id, new[]
            {
                new CreateOrderItemDto(headphones.Id, 999)
            })));

        Assert.Contains("Insufficient stock", ex.Message);
        var after = await db.Context.Products.FindAsync(headphones.Id);
        Assert.Equal(10, after!.StockQuantity); // unchanged
        Assert.Empty(await db.Context.Orders.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_UnknownProduct_Throws()
    {
        using var db = new TestDbContext();
        var (_, _, _, customer) = TestSeed.Basic(db.Context);
        var service = new OrderService(db.Context);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateAsync(new CreateOrderDto(customer.Id, new[]
            {
                new CreateOrderItemDto(9999, 1)
            })));
    }

    [Fact]
    public async Task DeleteAsync_ReturnsStockToInventory()
    {
        using var db = new TestDbContext();
        var (_, headphones, _, customer) = TestSeed.Basic(db.Context);
        var service = new OrderService(db.Context);

        var order = await service.CreateAsync(new CreateOrderDto(customer.Id, new[]
        {
            new CreateOrderItemDto(headphones.Id, 3)
        }));
        Assert.Equal(7, (await db.Context.Products.FindAsync(headphones.Id))!.StockQuantity);

        await service.DeleteAsync(order.Id);

        Assert.Equal(10, (await db.Context.Products.FindAsync(headphones.Id))!.StockQuantity);
    }

    [Fact]
    public async Task UpdateStatusAsync_StaleRowVersion_ThrowsConcurrencyConflict()
    {
        using var db = new TestDbContext();
        var (_, headphones, _, customer) = TestSeed.Basic(db.Context);
        var service = new OrderService(db.Context);

        var order = await service.CreateAsync(new CreateOrderDto(customer.Id, new[]
        {
            new CreateOrderItemDto(headphones.Id, 1)
        }));

        var stale = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        var ex = await Assert.ThrowsAsync<ConcurrencyConflictException>(() =>
            service.UpdateStatusAsync(order.Id, new UpdateOrderDto(OrderStatus.Paid, stale)));
        Assert.Contains("changed by someone else", ex.Message);
    }
}
