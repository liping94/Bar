using System.Collections.Concurrent;
using System.Diagnostics;

namespace BarChip.View.Services.Diagnostics;

/// <summary>
/// 首屏分阶段诊断；不参与业务状态，也不向操作员展示计时。
/// </summary>
public static class OperationStartupMetrics
{
   private static readonly Stopwatch Clock = Stopwatch.StartNew();
   private static readonly ConcurrentDictionary<string, double> Stages = new();
   /// <summary>
   /// 创建当前数据的快照。
   /// </summary>
   /// <returns>当前对象的副本。</returns>
   public static IReadOnlyDictionary<string, double> Snapshot() => new Dictionary<string, double>(Stages);
   /// <summary>
   /// 标记当前编辑状态。
   /// </summary>
   /// <param name="stage">当前工位阶段。</param>
   public static void Mark(string stage)
   {
      var elapsed = Clock.Elapsed.TotalMilliseconds;
      if (Stages.TryAdd(stage, elapsed)) Trace.WriteLine($"Operation startup: {stage} {elapsed:F1} ms");
   }
   /// <summary>
   /// 开始记录启动阶段的耗时。
   /// </summary>
   public static void Begin()
   {
      Stages.Clear(); Clock.Restart(); Mark("login-success");
   }
}
