using BarChip.Core.Interfaces;

namespace BarChip.Core.Models;

public sealed class StationActionEventArgs : EventArgs
{
   public StationContext Context { get; init; } = null!;
   public int StationNo { get; init; }
   public IStationAction Action { get; init; } = null!;
   public int ActionIndex { get; init; }
   public ActionResult? Result { get; init; }
   public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.Now;
}


