using TaskFlow.Access.Repository.Tasks;
using TaskFlow.Core.Interfaces;
using TaskFlow.Models.Errors;
using TaskFlow.Models.Tasks;

namespace TaskFlow.Core.Application;

/// <summary>
/// Caso de uso de tareas. No duplica reglas de negocio: las validaciones viven en PKG_TASK.
/// Aquí solo se orquesta (escribir y releer) y se protege el contrato HTTP.
/// </summary>
public sealed class TasksCore(ITaskRepository repository) : ITasksCore
{
    public Task<PagedResult<TaskDto>> ListAsync(TaskQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var normalized = query with { Search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim() };
        return repository.ListAsync(normalized, cancellationToken);
    }

    public Task<TaskDto> GetAsync(long id, CancellationToken cancellationToken = default) =>
        repository.GetAsync(id, cancellationToken);

    public async Task<TaskDto> CreateAsync(TaskWriteRequest request, CancellationToken cancellationToken = default)
    {
        EnsureBody(request);
        var id = await repository.CreateAsync(request, cancellationToken);
        return await repository.GetAsync(id, cancellationToken);
    }

    public async Task<TaskDto> UpdateAsync(long id, TaskWriteRequest request, CancellationToken cancellationToken = default)
    {
        EnsureBody(request);
        await repository.UpdateAsync(id, request, cancellationToken);
        return await repository.GetAsync(id, cancellationToken);
    }

    public async Task<ToggleResultDto> ToggleAsync(long id, CancellationToken cancellationToken = default)
    {
        var completed = await repository.ToggleAsync(id, cancellationToken);
        return new ToggleResultDto(id, completed);
    }

    public Task DeleteAsync(long id, CancellationToken cancellationToken = default) =>
        repository.DeleteAsync(id, cancellationToken);

    public Task<TaskSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default) =>
        repository.GetSummaryAsync(cancellationToken);

    private static void EnsureBody(TaskWriteRequest? request)
    {
        if (request is null)
        {
            throw new BusinessException(ErrorKind.Validation, 0, "El cuerpo de la solicitud es obligatorio");
        }
    }
}
