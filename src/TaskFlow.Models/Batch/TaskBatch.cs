namespace TaskFlow.Models.Batch;

/// <summary>Fila de carga masiva. Se recibe "en crudo": la validación la hace PKG_TASK_BATCH.</summary>
public sealed record BatchTaskRow(string? Title, string? Description, string? Priority, string? DueDate);

public sealed record BulkImportRequest(string? Source, IReadOnlyList<BatchTaskRow>? Tasks);

public sealed record BulkImportResult(long BatchId, int Total, int Inserted, int Rejected, double ElapsedMs);

public sealed record BatchRowError(long StagingId, string? Title, string? Priority, string? DueDate, string Error);

public sealed record PurgeResult(int Deleted);

/// <summary>
/// Encapsulate Collection: el lote expone sus filas como solo lectura y entrega
/// las "columnas" que necesita el array binding de ODP.NET (arreglos asociativos PL/SQL),
/// sin que el repositorio ni el controlador manipulen la lista interna.
/// </summary>
public sealed class TaskBatch
{
    public const int MaxRows = 50_000;

    private readonly List<BatchTaskRow> _rows;

    public TaskBatch(string source, IEnumerable<BatchTaskRow> rows)
    {
        Source = string.IsNullOrWhiteSpace(source) ? "API" : source.Trim();
        _rows = [.. rows];
    }

    public string Source { get; }

    public int Count => _rows.Count;

    public IReadOnlyList<BatchTaskRow> Rows => _rows.AsReadOnly();

    public string?[] Titles() => [.. _rows.Select(r => r.Title)];

    public string?[] Descriptions() => [.. _rows.Select(r => r.Description)];

    public string?[] Priorities() => [.. _rows.Select(r => r.Priority)];

    public string?[] DueDates() => [.. _rows.Select(r => r.DueDate)];
}
