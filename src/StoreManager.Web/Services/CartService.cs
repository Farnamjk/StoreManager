using StoreManager.Web.Models;

namespace StoreManager.Web.Services;

public sealed class CartItem
{
    public required ProductDto Product { get; init; }
    public int Quantity { get; set; }
    public decimal LineTotal => Product.Price * Quantity;
}

/// <summary>Per-circuit shopping cart, kept in memory.</summary>
public sealed class CartService
{
    private readonly List<CartItem> _items = [];

    public IReadOnlyList<CartItem> Items => _items;
    public int Count => _items.Sum(i => i.Quantity);
    public decimal Total => _items.Sum(i => i.LineTotal);

    public event Action? Changed;

    public void Add(ProductDto product, int quantity)
    {
        quantity = Math.Clamp(quantity, 1, Math.Max(1, product.StockQuantity));
        var existing = _items.FirstOrDefault(i => i.Product.Id == product.Id);
        if (existing is null)
        {
            _items.Add(new CartItem { Product = product, Quantity = quantity });
        }
        else
        {
            existing.Quantity = Math.Min(existing.Quantity + quantity, product.StockQuantity);
        }
        Changed?.Invoke();
    }

    public void SetQuantity(int productId, int quantity)
    {
        var item = _items.FirstOrDefault(i => i.Product.Id == productId);
        if (item is null)
        {
            return;
        }
        if (quantity <= 0)
        {
            _items.Remove(item);
        }
        else
        {
            item.Quantity = Math.Min(quantity, item.Product.StockQuantity);
        }
        Changed?.Invoke();
    }

    public void Remove(int productId)
    {
        _items.RemoveAll(i => i.Product.Id == productId);
        Changed?.Invoke();
    }

    public void Clear()
    {
        _items.Clear();
        Changed?.Invoke();
    }
}
