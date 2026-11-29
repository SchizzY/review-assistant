using System.Data;
using Microsoft.Data.SqlClient;

namespace SampleShop.Data;

public sealed class CustomerRepository(string connectionString)
{
    public async Task<string?> FindEmailAsync(int customerId, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("SELECT Email FROM Customers WHERE Id = @id", connection);
        command.Parameters.Add("@id", SqlDbType.Int).Value = customerId;
        return (string?)await command.ExecuteScalarAsync(cancellationToken);
    }
}
