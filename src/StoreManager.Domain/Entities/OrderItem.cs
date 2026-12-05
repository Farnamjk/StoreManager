namespace StoreManager.Domain.Entities;

public class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int ProductId { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }

    /// <summary>Quantity * UnitPrice, computed when the order is created.</summary>
    public decimal LineTotal => Quantity * UnitPrice;

    public Order? Order { get; set; }
    public Product? Product { get; set; }
}
