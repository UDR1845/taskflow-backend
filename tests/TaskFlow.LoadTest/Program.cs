using System.Diagnostics;
using System.Globalization;
using System.Text;
using TaskFlow.Access.Connection;
using TaskFlow.Access.Repository.Batch;
using TaskFlow.Access.Repository.Tasks;
using TaskFlow.LoadTest;
using TaskFlow.Models.Batch;
using TaskFlow.Models.Tasks;

// -----------------------------------------------------------------------------
// Prueba de volumen y rendimiento: ANTES (SQL embebido, fila por fila / filtrado
// en memoria) vs DESPUÉS (Stored Procedures con FORALL/BULK COLLECT y paginación
// en servidor). Uso:
//   dotnet run -c Release --project tests/TaskFlow.LoadTest -- --rows 10000 --queries 50 --concurrency 50
// Variable de entorno requerida: TASKFLOW_DB (cadena de conexión ODP.NET).
// -----------------------------------------------------------------------------
var rows = ReadArg("--rows", 10_000);
var queries = ReadArg("--queries", 50);
var concurrency = ReadArg("--concurrency", 50);
var output = ReadText("--out", "results");
var connectionString = Environment.GetEnvironmentVariable("TASKFLOW_DB")
    ?? throw new InvalidOperationException("Defina la variable de entorno TASKFLOW_DB");

const string Prefix = "__LT__";
var factory = new OracleConnectionFactory(connectionString);
var baseline = new InlineSqlBaseline(connectionString);
var tasks = new TaskRepository(factory);
var batch = new BatchRepository(factory);
var results = new List<Result>();

Console.WriteLine($"TaskFlow load test | filas={rows} consultas={queries} concurrencia={concurrency}");
await baseline.CleanupAsync(Prefix);

// Calentamiento del pool y de la caché de sentencias
await tasks.GetSummaryAsync();

// 1) Escritura masiva ---------------------------------------------------------
var data = Enumerable.Range(1, rows)
    .Select(i => (Title: $"{Prefix} {i}", Priority: (i % 3) switch { 0 => "Alta", 1 => "Media", _ => "Baja" },
                  Due: (DateTime?)new DateTime(2031, 1, 1, 0, 0, 0, DateTimeKind.Unspecified).AddDays(i % 90)))
    .ToList();

Console.WriteLine("  [1/3] Inserción ANTES (fila por fila)...");
var before = await Measure(() => baseline.InsertRowByRowAsync(data));
results.Add(new Result("Inserción masiva", "ANTES: INSERT+COMMIT por fila (SQL embebido)", rows, before));
await baseline.CleanupAsync(Prefix);

Console.WriteLine("  [1/3] Inserción DESPUÉS (SP masivo)...");
BulkImportResult? imported = null;
var after = await Measure(async () =>
{
    var batchRows = data.Select(d => new BatchTaskRow(d.Title, "carga masiva", d.Priority,
        d.Due?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
    imported = await batch.ImportAsync(new TaskBatch("LOADTEST", batchRows));
});
results.Add(new Result("Inserción masiva", "DESPUÉS: PKG_TASK_BATCH.SP_IMPORT (FORALL/BULK COLLECT)", rows, after));
Console.WriteLine($"        Lote {imported?.BatchId}: insertadas={imported?.Inserted} rechazadas={imported?.Rejected}");

// 2) Consulta del tablero (filtro + orden + página + contadores) --------------
Console.WriteLine("  [2/3] Consultas del tablero...");
var listBefore = await Measure(async () =>
{
    for (var i = 0; i < queries; i++)
    {
        await baseline.ListInMemoryAsync(Prefix, "Alta", 1, 10);
    }
});
results.Add(new Result("Consulta paginada", "ANTES: SELECT de todo + filtro/orden/contadores en memoria", queries, listBefore));

var listAfter = await Measure(async () =>
{
    for (var i = 0; i < queries; i++)
    {
        await tasks.ListAsync(new TaskQuery(Priority: "Alta", Search: Prefix, Page: 1, PageSize: 10));
        await tasks.GetSummaryAsync();
    }
});
results.Add(new Result("Consulta paginada", "DESPUÉS: PKG_TASK.SP_LIST + SP_SUMMARY (SYS_REFCURSOR)", queries, listAfter));

// 3) Concurrencia sobre el pool de conexiones ---------------------------------
Console.WriteLine("  [3/3] Concurrencia...");
var latencies = new List<double>();
var concurrent = await Measure(async () =>
{
    var calls = Enumerable.Range(0, concurrency).Select(async i =>
    {
        var sw = Stopwatch.StartNew();
        await tasks.ListAsync(new TaskQuery(Search: Prefix, Page: 1 + (i % 5), PageSize: 20, Sort: "priority"));
        sw.Stop();
        lock (latencies)
        {
            latencies.Add(sw.Elapsed.TotalMilliseconds);
        }
    });
    await Task.WhenAll(calls);
});
latencies.Sort();
results.Add(new Result("Concurrencia", $"DESPUÉS: {concurrency} SP_LIST simultáneos (pool ODP.NET)", concurrency, concurrent,
    P50: Percentile(latencies, 0.50), P95: Percentile(latencies, 0.95)));

var removed = await baseline.CleanupAsync(Prefix);
Console.WriteLine($"  Limpieza: {removed} filas de prueba eliminadas");

// Reporte ---------------------------------------------------------------------
var report = BuildReport(results, rows);
Console.WriteLine();
Console.WriteLine(report);
Directory.CreateDirectory(output);
var file = Path.Combine(output, $"load-test-{DateTime.Now:yyyyMMdd-HHmmss}.md");
await File.WriteAllTextAsync(file, report);
Console.WriteLine($"Reporte guardado en {file}");

// -----------------------------------------------------------------------------
static async Task<TimeSpan> Measure(Func<Task> action)
{
    var sw = Stopwatch.StartNew();
    await action();
    sw.Stop();
    return sw.Elapsed;
}

static double Percentile(List<double> sorted, double p) =>
    sorted.Count == 0 ? 0 : sorted[(int)Math.Clamp(Math.Ceiling(p * sorted.Count) - 1, 0, sorted.Count - 1)];

int ReadArg(string name, int fallback)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length && int.TryParse(args[index + 1], out var value) ? value : fallback;
}

string ReadText(string name, string fallback)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
}

static string BuildReport(List<Result> results, int rows)
{
    var inv = CultureInfo.InvariantCulture;
    var sb = new StringBuilder();
    sb.AppendLine(inv, $"# Prueba de carga TaskFlow — {DateTime.Now:yyyy-MM-dd HH:mm}");
    sb.AppendLine();
    sb.AppendLine(inv, $"Volumen: {rows} registros · núcleos lógicos: {Environment.ProcessorCount} · {Environment.OSVersion}");
    sb.AppendLine();
    sb.AppendLine("| Escenario | Estrategia | Operaciones | Tiempo total (ms) | Throughput (op/s) | p50 (ms) | p95 (ms) |");
    sb.AppendLine("|---|---|---:|---:|---:|---:|---:|");
    foreach (var r in results)
    {
        var p50 = r.P50?.ToString("F1", inv) ?? "-";
        var p95 = r.P95?.ToString("F1", inv) ?? "-";
        sb.AppendLine(inv,
            $"| {r.Scenario} | {r.Strategy} | {r.Operations} | {r.Elapsed.TotalMilliseconds:F0} | {r.Operations / r.Elapsed.TotalSeconds:F1} | {p50} | {p95} |");
    }

    sb.AppendLine();
    foreach (var group in results.GroupBy(r => r.Scenario).Where(g => g.Count() == 2))
    {
        var antes = group.First().Elapsed.TotalMilliseconds;
        var despues = group.Last().Elapsed.TotalMilliseconds;
        sb.AppendLine(inv, $"- **{group.Key}**: {antes / despues:F1}x más rápido ({(1 - despues / antes) * 100:F1}% menos tiempo).");
    }

    return sb.ToString();
}

internal sealed record Result(string Scenario, string Strategy, int Operations, TimeSpan Elapsed, double? P50 = null, double? P95 = null);
