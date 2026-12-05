using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using StoreManager.Domain.Entities;
using StoreManager.Infrastructure.Persistence;

namespace StoreManager.Tests.Unit;

/// <summary>An AppDbContext backed by an in-memory SQLite database (one open connection per instance).</summary>
public sealed class TestDbContext : IDisposable
{
    private readonly SqliteConnection _connection;

    public TestDbContext()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;
        Context = new AppDbContext(options);
        Context.Database.EnsureCreated();
    }

    public AppDbContext Context { get; }

    public void Dispose()
    {
        Context.Dispose();
        _connection.Dispose();
    }
}

/// <summary>Seeds the minimal data the service unit tests need.</summary>
public static class TestSeed
{
    public static (Category Category, Product Headphones, Product Keyboard, Customer Customer) Basic(AppDbContext db)
    {
        var category = new Category { Name = "Electronics", Description = "Test category" };
        db.Categories.Add(category);
        db.SaveChanges();

        var headphones = new Product
        {
            Name = "Headphones", Description = "Test", Sku = "T-1001",
            Price = 100m, StockQuantity = 10, CategoryId = category.Id
        };
        var keyboard = new Product
        {
            Name = "Keyboard", Description = "Test", Sku = "T-1002",
            Price = 50m, StockQuantity = 5, CategoryId = category.Id
        };
        db.Products.AddRange(headphones, keyboard);

        var customer = new Customer { FullName = "Test User", Email = "test@example.com", Phone = "555" };
        db.Customers.Add(customer);
        db.SaveChanges();

        return (category, headphones, keyboard, customer);
    }
}
