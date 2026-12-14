using TaskFlow.Models.Tasks;

namespace TaskFlow.Access.Repository.Tasks;

/// <summary>Contrato de acceso a datos de tareas. La implementación solo invoca PKG_TASK.</summary>
public interface ITaskRepository
{
    Task<PagedResult<TaskDto>> ListAsync(TaskQuery query, CancellationToken cancellationToken = default);

    Task<TaskDto> GetAsync(long id, CancellationToken cancellationToken = default);

    Task<long> CreateAsync(TaskWriteRequest request, CancellationToken cancellationToken = default);

    Task UpdateAsync(long id, TaskWriteRequest request, CancellationToken cancellationToken = default);

    Task<bool> ToggleAsync(long id, CancellationToken cancellationToken = default);

    Task DeleteAsync(long id, CancellationToken cancellationToken = default);

    Task<TaskSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default);
}
