using SampleShop.Data;
using SampleShop.Models;

namespace SampleShop.Orders;

public sealed class OrderService(CustomerRepository customers)
{
    public decimal CalculateTotal(Order order) => order.Total;

    public async Task<string> DescribeAsync(Order order, CancellationToken cancellationToken)
    {
        var email = await customers.FindEmailAsync(order.CustomerId, cancellationToken) ?? "unknown customer";
        return $"Order {order.Id} for {email}: {order.Lines.Count} line(s), total {CalculateTotal(order):C}";
    }
}
