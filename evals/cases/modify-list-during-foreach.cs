using System.Collections.Generic;

public class Cart
{
    private readonly List<CartItem> _items = new();

    public void Add(CartItem item) => _items.Add(item);

    public void RemoveOutOfStock()
    {
        foreach (var item in _items)
        {
            if (item.Quantity == 0)
            {
                _items.Remove(item);
            }
        }
    }
}

public record CartItem(string Sku, int Quantity);
