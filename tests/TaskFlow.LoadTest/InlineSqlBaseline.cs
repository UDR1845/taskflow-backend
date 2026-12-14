using Oracle.ManagedDataAccess.Client;

namespace TaskFlow.LoadTest;

/// <summary>
/// "ANTES": acceso a datos ingenuo con SQL embebido en la aplicación, equivalente a
/// trasladar tal cual la lógica del Consolidado 2 (que cargaba todas las tareas y
/// filtraba/ordenaba en memoria) a un backend sin Stored Procedures.
/// Se mantiene SOLO como línea base de la prueba de carga; la API no lo usa.
/// </summary>
internal sealed class InlineSqlBaseline(string connectionString)
{
    /// <summary>Una sentencia INSERT + COMMIT por tarea (N idas y vueltas).</summary>
    public async Task InsertRowByRowAsync(IReadOnlyList<(string Title, string Priority, DateTime? Due)> rows)
    {
        await using var connection = new OracleConnection(connectionString);
        await connection.OpenAsync();
        foreach (var row in rows)
        {
            await using var transaction = connection.BeginTransaction();
            await using var command = connection.CreateCommand();
            command.BindByName = true;
            command.CommandText =
                "INSERT INTO tf_task (title, description, priority_id, due_date) " +
                "VALUES (:title, :description, (SELECT priority_id FROM tf_priority WHERE code = :priority), :due)";
            command.Parameters.Add("title", row.Title);
            command.Parameters.Add("description", "carga masiva");
            command.Parameters.Add("priority", row.Priority);
            command.Parameters.Add("due", OracleDbType.Date, (object?)row.Due ?? DBNull.Value, System.Data.ParameterDirection.Input);
            await command.ExecuteNonQueryAsync();
            await transaction.CommitAsync();
        }
    }

    /// <summary>Trae TODAS las tareas y filtra/ordena/pagina en memoria (como filterTasks/sortTasks del C2).</summary>
    public async Task<int> ListInMemoryAsync(string search, string priority, int page, int pageSize)
    {
        var all = new List<(long Id, string Title, string Priority, int Completed, DateTime CreatedAt)>();
        await using var connection = new OracleConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT t.task_id, t.title, p.code, t.completed, t.created_at " +
            "FROM tf_task t JOIN tf_priority p ON p.priority_id = t.priority_id";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            all.Add((reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetInt32(3), reader.GetDateTime(4)));
        }

        // Contadores del tablero calculados en memoria (como pendingTasks/completedTasks del C2)
        var pending = all.Count(t => t.Completed == 0);
        var completed = all.Count(t => t.Completed == 1);

        var pageItems = all
            .Where(t => t.Priority == priority && t.Title.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(t => t.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return pageItems.Count + pending + completed;
    }

    public async Task<int> CleanupAsync(string titlePrefix)
    {
        await using var connection = new OracleConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM tf_task WHERE title LIKE :prefix";
        command.Parameters.Add("prefix", titlePrefix + "%");
        var deleted = await command.ExecuteNonQueryAsync();
        command.Parameters.Clear();
        command.CommandText = "DELETE FROM tf_batch WHERE source = 'LOADTEST'";
        await command.ExecuteNonQueryAsync();
        return deleted;
    }
}
