namespace BarChip.Core.Models;

public sealed class ActionExecutionRecord
{
   public string ActionName { get; init; } = string.Empty;
   public int ActionIndex { get; init; }
   public bool IsSuccess { get; init; }
   public string? Code { get; init; }
   public string? Message { get; init; }
   public DateTimeOffset StartedAt { get; init; }
   public DateTimeOffset FinishedAt { get; init; }
   public TimeSpan Duration => FinishedAt - StartedAt;
}


