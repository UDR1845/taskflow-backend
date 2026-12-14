namespace TaskFlow.Models.Tasks;

public sealed record TaskSummaryDto(long Total, long Pending, long Completed, long Overdue);

public sealed record ToggleResultDto(long Id, bool Completed);
