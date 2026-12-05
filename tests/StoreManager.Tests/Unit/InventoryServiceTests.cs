using StoreManager.Application.Common;
using StoreManager.Application.Services;

namespace StoreManager.Tests.Unit;

public class InventoryServiceTests
{
    [Fact]
    public async Task GetLowStockAsync_ReturnsOnlyLowStockProducts()
    {
        using var db = new TestDbContext();
        var (_, headphones, keyboard, _) = TestSeed.Basic(db.Context);
        headphones.LowStockThreshold = 10; // stock 10 -> at threshold
        keyboard.LowStockThreshold = 10;   // stock 5 -> below threshold
        await db.Context.SaveChangesAsync();
        var service = new InventoryService(db.Context);

        var result = await service.GetLowStockAsync(new PagedQuery());

        Assert.Equal(2, result.TotalCount);
    }

    [Fact]
    public async Task GetLowStockAsync_ExcludesWellStockedProducts()
    {
        using var db = new TestDbContext();
        var (_, headphones, _, _) = TestSeed.Basic(db.Context);
        headphones.LowStockThreshold = 5; // stock 10 -> fine
        await db.Context.SaveChangesAsync();
        var service = new InventoryService(db.Context);

        var result = await service.GetLowStockAsync(new PagedQuery());

        Assert.Equal(1, result.TotalCount); // only the keyboard (stock 5, threshold 10)
    }

    [Fact]
    public async Task AdjustStockAsync_Restock_IncreasesStockAndRecordsAdjustment()
    {
        using var db = new TestDbContext();
        var (_, headphones, _, _) = TestSeed.Basic(db.Context);
        var service = new InventoryService(db.Context);

        var adj = await service.AdjustStockAsync(headphones.Id, 5, "Weekly restock", "admin@storemanager.local");

        Assert.Equal(15, (await db.Context.Products.FindAsync(headphones.Id))!.StockQuantity);
        Assert.Equal(5, adj.QuantityChange);
        Assert.Equal("Weekly restock", adj.Reason);

        var history = await service.ListAdjustmentsAsync(headphones.Id, new PagedQuery());
        Assert.Single(history.Items);
    }

    [Fact]
    public async Task AdjustStockAsync_RemovingMoreThanStock_ThrowsAndKeepsStock()
    {
        using var db = new TestDbContext();
        var (_, headphones, _, _) = TestSeed.Basic(db.Context);
        var service = new InventoryService(db.Context);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.AdjustStockAsync(headphones.Id, -999, "Write-off", "admin@storemanager.local"));

        Assert.Equal(10, (await db.Context.Products.FindAsync(headphones.Id))!.StockQuantity);
    }

    [Fact]
    public async Task AdjustStockAsync_ZeroChange_Throws()
    {
        using var db = new TestDbContext();
        var (_, headphones, _, _) = TestSeed.Basic(db.Context);
        var service = new InventoryService(db.Context);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.AdjustStockAsync(headphones.Id, 0, "No-op", "admin@storemanager.local"));
    }
}
