namespace TaskFlow.Models.Tasks;

/// <summary>
/// Parameter Object de consulta paginada (antes: filterTasks(tasks, status, priority, searchTerm)
/// + sortTasks(tasks, order) en el navegador). Se envía completo a PKG_TASK.SP_LIST.
/// </summary>
public sealed record TaskQuery(
    string Status = "Todas",
    string Priority = "Todas",
    string? Search = null,
    string Sort = "recent",
    int Page = 1,
    int PageSize = 10);
