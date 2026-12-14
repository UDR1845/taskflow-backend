using Oracle.ManagedDataAccess.Client;

namespace TaskFlow.Access.Connection;

public interface IDbConnectionFactory
{
    Task<OracleConnection> OpenAsync(CancellationToken cancellationToken = default);

    Task<bool> PingAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Fábrica única de conexiones. El pool lo gestiona ODP.NET según la cadena de conexión
/// (Pooling, Min/Max Pool Size, Connection Lifetime, Statement Cache Size), por lo que
/// abrir/cerrar en cada operación solo toma/devuelve una conexión física del pool.
/// </summary>
public sealed class OracleConnectionFactory : IDbConnectionFactory
{
    private readonly string _connectionString;

    public OracleConnectionFactory(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        _connectionString = connectionString;
    }

    public async Task<OracleConnection> OpenAsync(CancellationToken cancellationToken = default)
    {
        var connection = new OracleConnection(_connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public async Task<bool> PingAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            return connection.State == System.Data.ConnectionState.Open;
        }
        catch (OracleException)
        {
            return false;
        }
    }
}
