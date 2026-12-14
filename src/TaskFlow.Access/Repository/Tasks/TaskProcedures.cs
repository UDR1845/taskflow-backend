namespace TaskFlow.Access.Repository.Tasks;

/// <summary>
/// Nombres de los Stored Procedures. Reemplaza las clases *Query con SQL embebido
/// (patrón usado en Customers-Backend): la aplicación ya no contiene SQL de negocio.
/// </summary>
internal static class TaskProcedures
{
    public const string Create = "PKG_TASK.SP_CREATE";
    public const string Update = "PKG_TASK.SP_UPDATE";
    public const string Toggle = "PKG_TASK.SP_TOGGLE";
    public const string Delete = "PKG_TASK.SP_DELETE";
    public const string Get = "PKG_TASK.SP_GET";
    public const string List = "PKG_TASK.SP_LIST";
    public const string Summary = "PKG_TASK.SP_SUMMARY";

    public const string Import = "PKG_TASK_BATCH.SP_IMPORT";
    public const string BatchErrors = "PKG_TASK_BATCH.SP_BATCH_ERRORS";
    public const string PurgeCompleted = "PKG_TASK_BATCH.SP_PURGE_COMPLETED";
}
