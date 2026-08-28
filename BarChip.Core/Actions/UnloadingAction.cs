using BarChip.Core.Models;

namespace BarChip.Core.Actions;

public class UnloadingAction() : ActionBase("下料")
{
   protected override Task<ActionResult> ExecuteCoreAsync(StationContext context, CancellationToken token)
   {
      token.ThrowIfCancellationRequested();
      context.SetValue("IsLoaded", false);
      context.SetValue("IsUnloaded", true);
      return Task.FromResult(ActionResult.Ok("下料完成。"));
   }
}


