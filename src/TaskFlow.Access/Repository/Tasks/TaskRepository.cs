using Oracle.ManagedDataAccess.Client;
using TaskFlow.Access.Common;
using TaskFlow.Access.Connection;
using TaskFlow.Models.Errors;
using TaskFlow.Models.Tasks;

namespace TaskFlow.Access.Repository.Tasks;

public sealed class TaskRepository(IDbConnectionFactory connectionFactory) : ITaskRepository
{
    public async Task<PagedResult<TaskDto>> ListAsync(TaskQuery query, CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        using var sp = new StoredProcedure(connection, TaskProcedures.List)
            .In("p_status", OracleDbType.Varchar2, query.Status)
            .In("p_priority", OracleDbType.Varchar2, query.Priority)
            .In("p_search", OracleDbType.Varchar2, query.Search)
            .In("p_sort", OracleDbType.Varchar2, query.Sort);
        var page = sp.InOut("p_page", OracleDbType.Int32, query.Page);
        var pageSize = sp.InOut("p_page_size", OracleDbType.Int32, query.PageSize);
        var total = sp.Out("p_total", OracleDbType.Decimal);
        var cursor = sp.Cursor("p_cursor");

        await sp.ExecuteAsync(cancellationToken);

        var items = await ReadTasksAsync(cursor, cancellationToken);
        return new PagedResult<TaskDto>(
            items,
            StoredProcedure.ToInt(page),
            StoredProcedure.ToInt(pageSize),
            StoredProcedure.ToLong(total));
    }

    public async Task<TaskDto> GetAsync(long id, CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        using var sp = new StoredProcedure(connection, TaskProcedures.Get)
            .In("p_task_id", OracleDbType.Int64, id);
        var cursor = sp.Cursor("p_cursor");

        await sp.ExecuteAsync(cancellationToken);

        var items = await ReadTasksAsync(cursor, cancellationToken);
        return items.Count > 0
            ? items[0]
            : throw new BusinessException(ErrorKind.NotFound, -20001, $"La tarea {id} no existe");
    }

    public async Task<long> CreateAsync(TaskWriteRequest request, CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        using var sp = new StoredProcedure(connection, TaskProcedures.Create)
            .In("p_title", OracleDbType.Varchar2, request.Title)
            .In("p_description", OracleDbType.Varchar2, request.Description)
            .In("p_priority", OracleDbType.Varchar2, request.Priority)
            .In("p_due_date", OracleDbType.Date, ToDate(request.DueDate));
        var taskId = sp.Out("p_task_id", OracleDbType.Decimal);

        await sp.ExecuteAsync(cancellationToken);
        return StoredProcedure.ToLong(taskId);
    }

    public async Task UpdateAsync(long id, TaskWriteRequest request, CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        using var sp = new StoredProcedure(connection, TaskProcedures.Update)
            .In("p_task_id", OracleDbType.Int64, id)
            .In("p_title", OracleDbType.Varchar2, request.Title)
            .In("p_description", OracleDbType.Varchar2, request.Description)
            .In("p_priority", OracleDbType.Varchar2, request.Priority)
            .In("p_due_date", OracleDbType.Date, ToDate(request.DueDate))
            .In("p_completed", OracleDbType.Int32, request.Completed is null ? null : request.Completed.Value ? 1 : 0);

        await sp.ExecuteAsync(cancellationToken);
    }

    public async Task<bool> ToggleAsync(long id, CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        using var sp = new StoredProcedure(connection, TaskProcedures.Toggle)
            .In("p_task_id", OracleDbType.Int64, id);
        var completed = sp.Out("p_completed", OracleDbType.Decimal);

        await sp.ExecuteAsync(cancellationToken);
        return StoredProcedure.ToInt(completed) == 1;
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        using var sp = new StoredProcedure(connection, TaskProcedures.Delete)
            .In("p_task_id", OracleDbType.Int64, id);

        await sp.ExecuteAsync(cancellationToken);
    }

    public async Task<TaskSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        using var sp = new StoredProcedure(connection, TaskProcedures.Summary);
        var total = sp.Out("p_total", OracleDbType.Decimal);
        var pending = sp.Out("p_pending", OracleDbType.Decimal);
        var completed = sp.Out("p_completed", OracleDbType.Decimal);
        var overdue = sp.Out("p_overdue", OracleDbType.Decimal);

        await sp.ExecuteAsync(cancellationToken);
        return new TaskSummaryDto(
            StoredProcedure.ToLong(total),
            StoredProcedure.ToLong(pending),
            StoredProcedure.ToLong(completed),
            StoredProcedure.ToLong(overdue));
    }

    private static async Task<List<TaskDto>> ReadTasksAsync(OracleParameter cursor, CancellationToken cancellationToken)
    {
        var tasks = new List<TaskDto>();
        await using var reader = StoredProcedure.ReadCursor(cursor);
        while (await reader.ReadAsync(cancellationToken))
        {
            tasks.Add(new TaskDto(
                Id: reader.GetInt64(0),
                Title: reader.GetString(1),
                Description: reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                Priority: reader.GetString(3),
                Completed: reader.GetInt32(4) == 1,
                CreatedAt: reader.GetDateTime(6),
                DueDate: reader.IsDBNull(5) ? null : DateOnly.FromDateTime(reader.GetDateTime(5)),
                Overdue: reader.GetInt32(7) == 1));
        }

        return tasks;
    }

    private static DateTime? ToDate(DateOnly? date) => date?.ToDateTime(TimeOnly.MinValue);
}
