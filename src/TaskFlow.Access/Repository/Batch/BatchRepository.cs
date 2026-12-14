using System.Diagnostics;
using Oracle.ManagedDataAccess.Client;
using TaskFlow.Access.Common;
using TaskFlow.Access.Connection;
using TaskFlow.Access.Repository.Tasks;
using TaskFlow.Models.Batch;

namespace TaskFlow.Access.Repository.Batch;

public interface IBatchRepository
{
    Task<BulkImportResult> ImportAsync(TaskBatch batch, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BatchRowError>> GetErrorsAsync(long batchId, CancellationToken cancellationToken = default);

    Task<PurgeResult> PurgeCompletedAsync(int olderThanDays, CancellationToken cancellationToken = default);
}

public sealed class BatchRepository(IDbConnectionFactory connectionFactory) : IBatchRepository
{
    private const int MaxTextLength = 1000;

    /// <summary>
    /// Una sola ida y vuelta: los arreglos viajan como arreglos asociativos PL/SQL
    /// (array binding) y PKG_TASK_BATCH hace FORALL + BULK COLLECT del lado del servidor.
    /// </summary>
    public async Task<BulkImportResult> ImportAsync(TaskBatch batch, CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        using var sp = new StoredProcedure(connection, TaskProcedures.Import)
            .In("p_source", OracleDbType.Varchar2, batch.Source)
            .InArray("p_titles", batch.Titles(), MaxTextLength)
            .InArray("p_descriptions", batch.Descriptions(), MaxTextLength)
            .InArray("p_priorities", batch.Priorities(), MaxTextLength)
            .InArray("p_due_dates", batch.DueDates(), MaxTextLength);
        var batchId = sp.Out("p_batch_id", OracleDbType.Decimal);
        var inserted = sp.Out("p_inserted", OracleDbType.Decimal);
        var rejected = sp.Out("p_rejected", OracleDbType.Decimal);

        await sp.ExecuteAsync(cancellationToken);
        stopwatch.Stop();

        return new BulkImportResult(
            StoredProcedure.ToLong(batchId),
            batch.Count,
            StoredProcedure.ToInt(inserted),
            StoredProcedure.ToInt(rejected),
            stopwatch.Elapsed.TotalMilliseconds);
    }

    public async Task<IReadOnlyList<BatchRowError>> GetErrorsAsync(long batchId, CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        using var sp = new StoredProcedure(connection, TaskProcedures.BatchErrors)
            .In("p_batch_id", OracleDbType.Int64, batchId);
        var cursor = sp.Cursor("p_cursor");

        await sp.ExecuteAsync(cancellationToken);

        var errors = new List<BatchRowError>();
        await using var reader = StoredProcedure.ReadCursor(cursor);
        while (await reader.ReadAsync(cancellationToken))
        {
            errors.Add(new BatchRowError(
                reader.GetInt64(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.GetString(4)));
        }

        return errors;
    }

    public async Task<PurgeResult> PurgeCompletedAsync(int olderThanDays, CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        using var sp = new StoredProcedure(connection, TaskProcedures.PurgeCompleted)
            .In("p_older_than_days", OracleDbType.Int32, olderThanDays);
        var deleted = sp.Out("p_deleted", OracleDbType.Decimal);

        await sp.ExecuteAsync(cancellationToken);
        return new PurgeResult(StoredProcedure.ToInt(deleted));
    }
}
