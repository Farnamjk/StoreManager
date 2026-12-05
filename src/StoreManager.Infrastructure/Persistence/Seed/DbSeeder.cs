using Microsoft.EntityFrameworkCore;
using StoreManager.Application.Interfaces;
using StoreManager.Domain.Entities;
using StoreManager.Infrastructure.Persistence;

namespace StoreManager.Infrastructure.Persistence.Seed;

/// <summary>
/// Seeds realistic demo data on first run (only when the database is empty).
/// Demo accounts: admin@storemanager.local / Admin123! (Admin),
/// user@storemanager.local / User123! (Customer).
/// </summary>
public class DbSeeder(AppDbContext db, IPasswordHasher hasher)
{
    public async Task SeedAsync(CancellationToken ct = default)
    {
        if (await db.Users.AnyAsync(ct))
            return; // already seeded

        var electronics = new Category { Name = "Electronics", Description = "Phones, laptops and accessories" };
        var home = new Category { Name = "Home & Kitchen", Description = "Appliances and kitchenware" };
        var sports = new Category { Name = "Sports & Outdoors", Description = "Fitness and outdoor gear" };
        db.Categories.AddRange(electronics, home, sports);
        await db.SaveChangesAsync(ct);

        var products = new[]
        {
            new Product { Name = "Wireless Noise-Cancelling Headphones", Description = "Over-ear Bluetooth headphones, 30h battery", Sku = "ELC-1001", Price = 129.99m, StockQuantity = 25, CategoryId = electronics.Id },
            new Product { Name = "Mechanical Keyboard (RGB)", Description = "Hot-swappable mechanical keyboard, US layout", Sku = "ELC-1002", Price = 89.50m, StockQuantity = 40, CategoryId = electronics.Id },
            new Product { Name = "27\" 4K Monitor", Description = "IPS panel, HDR400, USB-C", Sku = "ELC-1003", Price = 349.00m, StockQuantity = 12, CategoryId = electronics.Id },
            new Product { Name = "Portable SSD 1TB", Description = "USB 3.2 Gen 2, up to 1050 MB/s", Sku = "ELC-1004", Price = 99.99m, StockQuantity = 60, CategoryId = electronics.Id },
            new Product { Name = "Smart Speaker", Description = "Voice assistant, room-filling sound", Sku = "ELC-1005", Price = 49.99m, StockQuantity = 35, CategoryId = electronics.Id },
            new Product { Name = "Espresso Machine", Description = "15-bar pump, milk frother included", Sku = "HOM-2001", Price = 249.00m, StockQuantity = 8, CategoryId = home.Id },
            new Product { Name = "Air Fryer 5.5L", Description = "Digital touch panel, 8 presets", Sku = "HOM-2002", Price = 119.00m, StockQuantity = 18, CategoryId = home.Id },
            new Product { Name = "Cast Iron Skillet 28cm", Description = "Pre-seasoned, oven safe", Sku = "HOM-2003", Price = 39.95m, StockQuantity = 50, CategoryId = home.Id },
            new Product { Name = "Robot Vacuum Cleaner", Description = "LiDAR navigation, app control", Sku = "HOM-2004", Price = 299.00m, StockQuantity = 10, CategoryId = home.Id },
            new Product { Name = "Trail Running Shoes", Description = "Lightweight, waterproof membrane", Sku = "SPO-3001", Price = 139.95m, StockQuantity = 30, CategoryId = sports.Id },
            new Product { Name = "Yoga Mat Pro 6mm", Description = "Non-slip TPE, carry strap included", Sku = "SPO-3002", Price = 34.99m, StockQuantity = 75, CategoryId = sports.Id },
            new Product { Name = "Camping Tent 3-Person", Description = "4-season, 2.8 kg, quick setup", Sku = "SPO-3003", Price = 189.00m, StockQuantity = 15, CategoryId = sports.Id },
        };
        db.Products.AddRange(products);

        var customers = new[]
        {
            new Customer { FullName = "Sara Ahmadi", Email = "sara.ahmadi@example.com", Phone = "+1 416 555 0132" },
            new Customer { FullName = "David Chen", Email = "david.chen@example.com", Phone = "+1 647 555 0187" },
        };
        db.Customers.AddRange(customers);

        db.Users.AddRange(
            new User { Email = "admin@storemanager.local", PasswordHash = hasher.Hash("Admin123!"), Role = UserRole.Admin },
            new User { Email = "user@storemanager.local", PasswordHash = hasher.Hash("User123!"), Role = UserRole.Customer });

        await db.SaveChangesAsync(ct);

        // One sample order: Sara buys 2 headphones + 1 keyboard (stock decremented).
        var headphones = products[0];
        var keyboard = products[1];
        headphones.StockQuantity -= 2;
        keyboard.StockQuantity -= 1;

        var order = new Order
        {
            CustomerId = customers[0].Id,
            OrderDate = DateTime.UtcNow.AddDays(-2),
            Status = OrderStatus.Paid,
            Items =
            {
                new OrderItem { ProductId = headphones.Id, Quantity = 2, UnitPrice = headphones.Price },
                new OrderItem { ProductId = keyboard.Id, Quantity = 1, UnitPrice = keyboard.Price },
            }
        };
        order.TotalAmount = order.Items.Sum(i => i.LineTotal);
        db.Orders.Add(order);

        await db.SaveChangesAsync(ct);
    }
}
