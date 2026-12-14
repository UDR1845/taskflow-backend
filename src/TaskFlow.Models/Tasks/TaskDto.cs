namespace TaskFlow.Models.Tasks;

/// <summary>Tarea tal como la consume el frontend (contrato JSON).</summary>
public sealed record TaskDto(
    long Id,
    string Title,
    string Description,
    string Priority,
    bool Completed,
    DateTime CreatedAt,
    DateOnly? DueDate,
    bool Overdue);
