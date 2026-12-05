namespace StoreManager.Domain.Entities;

/// <summary>
/// A manual stock change (restock, correction, write-off). The audit trail
/// for inventory: who changed the stock, by how much, and why.
/// </summary>
public class StockAdjustment
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public int QuantityChange { get; set; } // +restock, -correction/write-off
    public string Reason { get; set; } = string.Empty;
    public string CreatedBy { get; set; } = string.Empty; // admin email
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Product? Product { get; set; }
}
