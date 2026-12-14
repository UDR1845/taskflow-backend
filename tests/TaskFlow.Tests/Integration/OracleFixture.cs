using Oracle.ManagedDataAccess.Client;
using TaskFlow.Access.Connection;

namespace TaskFlow.Tests.Integration;

/// <summary>
/// Conexión real a Oracle para pruebas de integración. Requiere la variable de entorno
/// TASKFLOW_DB (cadena de conexión ODP.NET). En CI la define el workflow.
/// Las pruebas crean datos con el prefijo "__IT__" y los eliminan al terminar.
/// </summary>
public sealed class OracleFixture : IAsyncLifetime
{
    public const string Prefix = "__IT__";

    public OracleFixture()
    {
        var connectionString = Environment.GetEnvironmentVariable("TASKFLOW_DB")
            ?? throw new InvalidOperationException(
                "Defina TASKFLOW_DB para ejecutar las pruebas de integración (o use --filter Category!=Integration)");
        ConnectionString = connectionString;
        Factory = new OracleConnectionFactory(connectionString);
    }

    public string ConnectionString { get; }

    public IDbConnectionFactory Factory { get; }

    public Task InitializeAsync() => CleanupAsync();

    public Task DisposeAsync() => CleanupAsync();

    /// <summary>Limpieza de datos de prueba (SQL directo permitido solo en el código de pruebas).</summary>
    private async Task CleanupAsync()
    {
        await using var connection = new OracleConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"DELETE FROM tf_task WHERE title LIKE '{Prefix}%'";
        await command.ExecuteNonQueryAsync();
        command.CommandText = $"DELETE FROM tf_batch WHERE source = '{Prefix}'";
        await command.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class OracleTestGroup : ICollectionFixture<OracleFixture>
{
    public const string Name = "oracle";
}
