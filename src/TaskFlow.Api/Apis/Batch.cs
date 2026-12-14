using Microsoft.AspNetCore.Mvc;
using TaskFlow.Core.Interfaces;
using TaskFlow.Models.Batch;

namespace TaskFlow.Api.Apis;

[ApiController]
[Route("api/tasks")]
public sealed class Batch(IBatchCore batchCore) : ControllerBase
{
    /// <summary>Carga masiva de tareas (PKG_TASK_BATCH.SP_IMPORT: FORALL + BULK COLLECT).</summary>
    [HttpPost("batch")]
    [RequestSizeLimit(30_000_000)]
    public async Task<ActionResult<BulkImportResult>> Import(BulkImportRequest request, CancellationToken cancellationToken) =>
        Ok(await batchCore.ImportAsync(request, cancellationToken));

    [HttpGet("batch/{batchId:long}/errors")]
    public async Task<ActionResult<IReadOnlyList<BatchRowError>>> Errors(long batchId, CancellationToken cancellationToken) =>
        Ok(await batchCore.GetErrorsAsync(batchId, cancellationToken));

    /// <summary>Depura tareas completadas hace más de N días (PKG_TASK_BATCH.SP_PURGE_COMPLETED).</summary>
    [HttpDelete("completed")]
    public async Task<ActionResult<PurgeResult>> Purge([FromQuery] int olderThanDays = 30, CancellationToken cancellationToken = default) =>
        Ok(await batchCore.PurgeCompletedAsync(olderThanDays, cancellationToken));
}
