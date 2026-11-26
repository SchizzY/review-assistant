using System;
using System.Text.Json;

public class OrderParser
{
    public Order Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Order>(json)!;
        }
        catch (JsonException ex)
        {
            Console.Error.WriteLine($"Failed to parse order: {ex.Message}");
            throw ex;
        }
    }
}

public record Order(int Id, decimal Total);
