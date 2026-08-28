using BarChip.Core.Models;

namespace BarChip.Core.Actions;

/// <summary>
/// 上料动作
/// </summary>
public class LoadingAction() : ActionBase("上料")
{
   protected override Task<ActionResult> ExecuteCoreAsync(StationContext context, CancellationToken token)
   {
      token.ThrowIfCancellationRequested();
      context.SetValue("IsLoaded", true);
      return Task.FromResult(ActionResult.Ok("上料完成。"));
   }
}


