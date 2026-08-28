using BarChip.Core.Enums;

namespace BarChip.Core.Models;

public sealed class StationStatusChangedEventArgs : EventArgs
{
   public StationMode StationMode { get; init; }
   public int StationNo { get; init; }
   public string Prefix { get; init; } = string.Empty;
   public StationStatus OldStatus { get; init; }
   public StationStatus NewStatus { get; init; }
   public string? Message { get; init; }
   public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.Now;
}


