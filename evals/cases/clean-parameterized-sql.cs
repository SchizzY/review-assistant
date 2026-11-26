using System.Data;
using Microsoft.Data.SqlClient;

public class UserRepository
{
    private readonly string _connectionString;

    public UserRepository(string connectionString) => _connectionString = connectionString;

    public int CountByEmail(string email)
    {
        using var connection = new SqlConnection(_connectionString);
        connection.Open();
        using var command = new SqlCommand("SELECT COUNT(*) FROM Users WHERE Email = @email", connection);
        command.Parameters.Add("@email", SqlDbType.NVarChar, 256).Value = email;
        return (int)command.ExecuteScalar();
    }
}
