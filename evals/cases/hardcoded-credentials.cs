using Microsoft.Data.SqlClient;

public static class Db
{
    // Fake credential, written for this eval case.
    private const string ConnectionString =
        "Server=prod-sql.example.com;Database=Billing;User Id=billing_app;Password=Spring2024!;";

    public static SqlConnection Open()
    {
        var connection = new SqlConnection(ConnectionString);
        connection.Open();
        return connection;
    }
}
