using System.Collections.Concurrent;
using System.Diagnostics;

namespace BarChip.View.Services;

/// <summary>首屏分阶段诊断；不参与业务状态，也不向操作员展示计时。</summary>
public static class OperationStartupMetrics
{
   private static readonly Stopwatch Clock = Stopwatch.StartNew();
   private static readonly ConcurrentDictionary<string, double> Stages = new();
   public static IReadOnlyDictionary<string, double> Snapshot() => new Dictionary<string, double>(Stages);
   public static void Mark(string stage)
   {
      var elapsed = Clock.Elapsed.TotalMilliseconds;
      if (Stages.TryAdd(stage, elapsed)) Trace.WriteLine($"Operation startup: {stage} {elapsed:F1} ms");
   }
   public static void Begin()
   {
      Stages.Clear(); Clock.Restart(); Mark("login-success");
   }
}
