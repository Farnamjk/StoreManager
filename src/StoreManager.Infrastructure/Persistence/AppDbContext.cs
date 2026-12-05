using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage;
using StoreManager.Application.Interfaces;
using StoreManager.Domain.Entities;

namespace StoreManager.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : DbContext(options), IAppDbContext
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();

    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken ct = default)
        => Database.BeginTransactionAsync(ct);

    public override EntityEntry<TEntity> Entry<TEntity>(TEntity entity) where TEntity : class
        => base.Entry(entity);

    public override int SaveChanges()
    {
        RegenerateRowVersions();
        return base.SaveChanges();
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        RegenerateRowVersions();
        return base.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Gives every modified Product/Order a fresh concurrency token. The
    /// WHERE clause of the UPDATE still uses the ORIGINAL token value, so a
    /// stale client token fails with DbUpdateConcurrencyException (409).
    /// </summary>
    private void RegenerateRowVersions()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.Entity is Product or Order && entry.State == EntityState.Modified)
                entry.Property("RowVersion").CurrentValue = Guid.NewGuid().ToByteArray()[..8];
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Product>(e =>
        {
            e.Property(p => p.Price).HasPrecision(18, 2);
            // Plain concurrency token (ValueGenerated.Never): SQLite has no
            // server-side rowversion, so the token is assigned in the entity
            // constructor and regenerated on every update in SaveChangesAsync.
            e.Property(p => p.RowVersion).IsConcurrencyToken();
            e.HasIndex(p => p.Sku).IsUnique();
            e.HasIndex(p => p.CategoryId);
            e.HasQueryFilter(p => !p.IsDeleted);
            e.HasOne(p => p.Category)
                .WithMany(c => c.Products)
                .HasForeignKey(p => p.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Category>(e =>
        {
            e.HasQueryFilter(c => !c.IsDeleted);
        });

        modelBuilder.Entity<Customer>(e =>
        {
            e.HasIndex(c => c.Email).IsUnique();
            e.HasQueryFilter(c => !c.IsDeleted);
        });

        modelBuilder.Entity<User>(e =>
        {
            e.HasIndex(u => u.Email).IsUnique();
            e.Property(u => u.Role).HasConversion<string>();
        });

        modelBuilder.Entity<Order>(e =>
        {
            e.Property(o => o.TotalAmount).HasPrecision(18, 2);
            e.Property(o => o.Status).HasConversion<string>();
            e.Property(o => o.RowVersion).IsConcurrencyToken();
            e.HasIndex(o => o.CustomerId);
            e.HasIndex(o => o.OrderDate);
            e.HasOne(o => o.Customer)
                .WithMany(c => c.Orders)
                .HasForeignKey(o => o.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<OrderItem>(e =>
        {
            e.Property(i => i.UnitPrice).HasPrecision(18, 2);
            e.HasOne(i => i.Order)
                .WithMany(o => o.Items)
                .HasForeignKey(i => i.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(i => i.Product)
                .WithMany(p => p.OrderItems)
                .HasForeignKey(i => i.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RefreshToken>(e =>
        {
            e.HasIndex(t => t.TokenHash);
            e.HasOne(t => t.User)
                .WithMany()
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AuditLog>(e =>
        {
            e.HasIndex(a => new { a.EntityName, a.CreatedAt });
            e.HasIndex(a => a.CreatedAt);
        });

        modelBuilder.Entity<Coupon>(e =>
        {
            e.HasIndex(c => c.Code).IsUnique();
            e.Property(c => c.DiscountValue).HasPrecision(18, 2);
            e.Property(c => c.MinOrderTotal).HasPrecision(18, 2);
            e.Property(c => c.DiscountType).HasConversion<string>();
        });

        modelBuilder.Entity<Notification>(e =>
        {
            e.HasIndex(n => new { n.UserId, n.CreatedAt });
            e.HasIndex(n => n.CreatedAt);
        });

        modelBuilder.Entity<Payment>(e =>
        {
            e.HasIndex(p => p.OrderId);
            e.Property(p => p.Amount).HasPrecision(18, 2);
            e.Property(p => p.Status).HasConversion<string>();
            e.HasOne(p => p.Order)
                .WithMany()
                .HasForeignKey(p => p.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StockAdjustment>(e =>
        {
            e.HasIndex(s => s.ProductId);
            e.HasOne(s => s.Product)
                .WithMany()
                .HasForeignKey(s => s.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Order>(e =>
        {
            e.Property(o => o.DiscountAmount).HasPrecision(18, 2);
            e.Property(o => o.PaymentStatus).HasConversion<string>();
        });
    }
}
