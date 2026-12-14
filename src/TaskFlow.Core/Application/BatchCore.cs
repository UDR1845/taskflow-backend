using TaskFlow.Access.Repository.Batch;
using TaskFlow.Core.Interfaces;
using TaskFlow.Models.Batch;
using TaskFlow.Models.Errors;

namespace TaskFlow.Core.Application;

public sealed class BatchCore(IBatchRepository repository) : IBatchCore
{
    public Task<BulkImportResult> ImportAsync(BulkImportRequest request, CancellationToken cancellationToken = default)
    {
        if (request?.Tasks is null || request.Tasks.Count == 0)
        {
            throw new BusinessException(ErrorKind.Validation, 0, "El lote debe contener al menos una tarea");
        }

        if (request.Tasks.Count > TaskBatch.MaxRows)
        {
            throw new BusinessException(ErrorKind.Validation, 0, $"El lote admite máximo {TaskBatch.MaxRows} tareas");
        }

        return repository.ImportAsync(new TaskBatch(request.Source ?? "API", request.Tasks), cancellationToken);
    }

    public Task<IReadOnlyList<BatchRowError>> GetErrorsAsync(long batchId, CancellationToken cancellationToken = default) =>
        repository.GetErrorsAsync(batchId, cancellationToken);

    public Task<PurgeResult> PurgeCompletedAsync(int olderThanDays, CancellationToken cancellationToken = default) =>
        repository.PurgeCompletedAsync(olderThanDays, cancellationToken);
}
