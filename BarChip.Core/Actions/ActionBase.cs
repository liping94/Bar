using BarChip.Core.Interfaces;
using BarChip.Core.Models;

namespace BarChip.Core.Actions;

public abstract class ActionBase(string name) : IStationAction
{
   public string Name { get; } = ValidateName(name);

   public async Task<ActionResult> ExecuteAsync(StationContext context, CancellationToken token)
   {
      ArgumentNullException.ThrowIfNull(context);
      token.ThrowIfCancellationRequested();

      return await ExecuteCoreAsync(context, token).ConfigureAwait(false)
         ?? ActionResult.Fail($"{Name} 未返回执行结果。");
   }

   protected abstract Task<ActionResult> ExecuteCoreAsync(StationContext context, CancellationToken token);

   private static string ValidateName(string value)
   {
      if (string.IsNullOrWhiteSpace(value))
      {
         throw new ArgumentException("动作名称不能为空。", nameof(value));
      }

      return value;
   }
}


