namespace SampleShop.Models;

public sealed record OrderLine(string Sku, int Quantity, decimal UnitPrice)
{
    public decimal Total => Quantity * UnitPrice;
}

public sealed record Order(int Id, int CustomerId, IReadOnlyList<OrderLine> Lines)
{
    public decimal Total => Lines.Sum(l => l.Total);
}
