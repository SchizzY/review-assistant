using System.Net.Http.Json;
using SampleShop.Models;

namespace SampleShop.Notifications;

// New: tells the warehouse service about each placed order.
public sealed class OrderNotifier
{
    public async void NotifyPlaced(Order order)
    {
        using var client = new HttpClient();
        await client.PostAsJsonAsync("https://warehouse.example.com/orders", new { order.Id, PlacedAt = DateTime.Now });
    }
}
