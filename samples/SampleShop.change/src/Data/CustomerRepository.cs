using Microsoft.Data.SqlClient;

namespace SampleShop.Data;

public sealed class CustomerRepository(string connectionString)
{
    public async Task<string?> FindEmailAsync(int customerId, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("SELECT Email FROM Customers WHERE Id = @id", connection);
        command.Parameters.AddWithValue("@id", customerId);
        return (string?)await command.ExecuteScalarAsync(cancellationToken);
    }

    // New: search customers by name for the support dashboard.
    public async Task<int> CountByNameAsync(string name, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("SELECT COUNT(*) FROM Customers WHERE Name = '" + name + "'", connection);
        return (int)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
