using SampleShop.Data;
using SampleShop.Models;

namespace SampleShop.Orders;

public sealed class OrderService(CustomerRepository customers)
{
    // New: 10% off orders of 100 or more.
    public decimal CalculateTotal(Order order) =>
        order.Total >= 100m ? decimal.Round(order.Total * 0.9m, 2) : order.Total;

    public async Task<string> DescribeAsync(Order order, CancellationToken cancellationToken)
    {
        var email = await customers.FindEmailAsync(order.CustomerId, cancellationToken) ?? "unknown customer";
        return $"Order {order.Id} for {email}: {order.Lines.Count} line(s), total {CalculateTotal(order):C}";
    }

    // New: synchronous version for the legacy reporting job.
    public string Describe(Order order)
    {
        try
        {
            return DescribeAsync(order, CancellationToken.None).Result;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Describe failed for order {order.Id}");
            throw ex;
        }
    }
}
