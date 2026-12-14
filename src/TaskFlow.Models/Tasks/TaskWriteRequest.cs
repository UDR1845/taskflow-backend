namespace TaskFlow.Models.Tasks;

/// <summary>
/// Parameter Object para crear/actualizar tareas: agrupa los datos que viajan
/// juntos hacia PKG_TASK.SP_CREATE / SP_UPDATE. Las reglas de validación
/// (obligatoriedad, longitudes, prioridad válida) viven en el package PL/SQL.
/// </summary>
public sealed record TaskWriteRequest(
    string Title,
    string? Description,
    string Priority,
    DateOnly? DueDate,
    bool? Completed = null);
