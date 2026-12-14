using Microsoft.AspNetCore.Mvc;
using TaskFlow.Core.Interfaces;
using TaskFlow.Models.Tasks;

namespace TaskFlow.Api.Apis;

[ApiController]
[Route("api/tasks")]
public sealed class Tasks(ITasksCore tasksCore) : ControllerBase
{
    /// <summary>Listado paginado con filtros (PKG_TASK.SP_LIST).</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<TaskDto>>> List([FromQuery] TaskQuery query, CancellationToken cancellationToken) =>
        Ok(await tasksCore.ListAsync(query, cancellationToken));

    [HttpGet("summary")]
    public async Task<ActionResult<TaskSummaryDto>> Summary(CancellationToken cancellationToken) =>
        Ok(await tasksCore.GetSummaryAsync(cancellationToken));

    [HttpGet("{id:long}")]
    public async Task<ActionResult<TaskDto>> Get(long id, CancellationToken cancellationToken) =>
        Ok(await tasksCore.GetAsync(id, cancellationToken));

    [HttpPost]
    public async Task<ActionResult<TaskDto>> Create(TaskWriteRequest request, CancellationToken cancellationToken)
    {
        var task = await tasksCore.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = task.Id }, task);
    }

    [HttpPut("{id:long}")]
    public async Task<ActionResult<TaskDto>> Update(long id, TaskWriteRequest request, CancellationToken cancellationToken) =>
        Ok(await tasksCore.UpdateAsync(id, request, cancellationToken));

    [HttpPatch("{id:long}/toggle")]
    public async Task<ActionResult<ToggleResultDto>> Toggle(long id, CancellationToken cancellationToken) =>
        Ok(await tasksCore.ToggleAsync(id, cancellationToken));

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken)
    {
        await tasksCore.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}
