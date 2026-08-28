using BarChip.Core.Models;

namespace BarChip.Core.Interfaces;

public interface IStationAction
{
   string Name { get; }
   Task<ActionResult> ExecuteAsync(StationContext context, CancellationToken token);
}


