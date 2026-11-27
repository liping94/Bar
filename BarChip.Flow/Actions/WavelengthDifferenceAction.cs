using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Flow.Operation;
using FlowEngine;

namespace BarChip.Flow.Actions;

/// <summary>在本颗 Chip 的光谱采集后，按工位规则一次写入全部波长差。</summary>
[FlowAction("builtin.wavelength-difference", "波长差计算", Icon = "Osa",
   Display = "使用当前 Chip 已采集的光谱点中心波长计算波长差。")]
public sealed class WavelengthDifferenceAction : BaseAction
{
   public override string Name => "波长差计算";

   public override Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      cancellationToken.ThrowIfCancellationRequested();
      if (!Enable)
         return Task.CompletedTask;

      var data = context.GetData<OperationRunData>();
      var wavelengths = data.Result.OsaPoints.ToDictionary(point => point.PointId, point => point.CenterWavelength);
      var results = new List<WavelengthDifferenceResult>();
      foreach (var point in data.PointPlan.Points(WavelengthDifferenceRule.SourceId))
      {
         cancellationToken.ThrowIfCancellationRequested();
         var rule = point.Configuration<WavelengthDifferenceRule>();
         if (!rule.IsEnabled)
            continue;

         // 减法使用最后写入的实测值，可空数值直接传递缺测状态。
         var minuend = wavelengths.GetValueOrDefault(rule.MinuendPointId.GetValueOrDefault());
         var subtrahend = wavelengths.GetValueOrDefault(rule.SubtrahendPointId.GetValueOrDefault());
         var difference = minuend - subtrahend;
         if (difference is { } value && !double.IsFinite(value))
            throw new InvalidOperationException($"波长差规则“{point.Name}”的差值超出有效范围。");
         results.Add(new WavelengthDifferenceResult
         {
            PointId = point.PointId,
            RuleName = point.Name.Trim(),
            Delta = difference
         });
      }
      // 一次提交完整列表，取消或计算异常时保留本次动作前的结果。
      cancellationToken.ThrowIfCancellationRequested();
      data.Result.WavelengthDifferences = results;
      return Task.CompletedTask;
   }
}
