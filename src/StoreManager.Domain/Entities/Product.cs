namespace StoreManager.Domain.Entities;

public class Product
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int StockQuantity { get; set; }
    public int CategoryId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    /// <summary>Public URL of the product image (served from /files/product-images/). Null when no image was uploaded.</summary>
    public string? ImageUrl { get; set; }

    /// <summary>At or below this stock level the product shows up in the low-stock list.</summary>
    public int LowStockThreshold { get; set; } = 10;

    /// <summary>Soft delete: true means the product is hidden from every query.</summary>
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }

    /// <summary>Optimistic-concurrency token: fresh random value per entity, regenerated on every update by AppDbContext.</summary>
    public byte[] RowVersion { get; set; } = Guid.NewGuid().ToByteArray()[..8];

    public Category? Category { get; set; }
    public ICollection<OrderItem> OrderItems { get; set; } = new List<OrderItem>();
}
