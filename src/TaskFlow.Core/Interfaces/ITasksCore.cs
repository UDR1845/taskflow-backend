using TaskFlow.Models.Batch;
using TaskFlow.Models.Tasks;

namespace TaskFlow.Core.Interfaces;

public interface ITasksCore
{
    Task<PagedResult<TaskDto>> ListAsync(TaskQuery query, CancellationToken cancellationToken = default);

    Task<TaskDto> GetAsync(long id, CancellationToken cancellationToken = default);

    Task<TaskDto> CreateAsync(TaskWriteRequest request, CancellationToken cancellationToken = default);

    Task<TaskDto> UpdateAsync(long id, TaskWriteRequest request, CancellationToken cancellationToken = default);

    Task<ToggleResultDto> ToggleAsync(long id, CancellationToken cancellationToken = default);

    Task DeleteAsync(long id, CancellationToken cancellationToken = default);

    Task<TaskSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default);
}

public interface IBatchCore
{
    Task<BulkImportResult> ImportAsync(BulkImportRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BatchRowError>> GetErrorsAsync(long batchId, CancellationToken cancellationToken = default);

    Task<PurgeResult> PurgeCompletedAsync(int olderThanDays, CancellationToken cancellationToken = default);
}
