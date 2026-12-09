using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Flow.Extensions;
using BarChip.Flow.Operation;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction(ActionId, ActionName, Display = "对Liv测试数据进行算法处理", Icon = "Calc", Availability = FlowActionAvailability.Demonstration, SupportsScript = true)]
public class CalculateAction : BaseAction
{
   public const string ActionId = "calc-action";
   private const string ActionName = "Liv数据算法处理";
   public override string Name => ActionName;

   /// <summary>
   /// 演示不依赖硬件的纯算法 Action 如何读取系统公共参数、工位校准系数、上游测量结果并回写带补偿结果点。
   /// </summary>
   public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      await context.WaitIfPausedAsync(cancellationToken);
      cancellationToken.ThrowIfCancellationRequested();
      if (!Enable) return;

      var data = context.GetData<OperationRunData>();

      // 1. 读取系统/计划公共参数与工位校准参数
      var common = context.TryGetCommonSettings<ITestPlanSettings>()?.CommonTestSettings;
      var machine = context.TryGetCommonSettings<IMachineTestConfiguration>()?.MachineTestSettings;
      var cal = data.Settings.Calibration;

      // 2. 读取上游动作已提交的结果（例如 LIV 节点写入的 Ith、OSA 节点写入的光谱点）
      var latestIth = data.Result.LivResults.LastOrDefault()?.Ith;
      var calibratedIth = latestIth is { } rawIth ? rawIth + cal.ThresholdOffset : (double?)null;
      var vfPoints = data.PointPlan.Points(VfPoint.SourceId);

      context.Log(
          $"算法处理参数：公共电压窗={common?.ChipVoltageMinimum ?? 0.5}~{common?.ChipVoltageMaximum ?? 3} V, "
          + $"机台市电={machine?.LineFrequencyHz ?? 50} Hz, "
          + $"校准系数(前光={cal.FrontCoefficient:G4}, 电压={cal.VoltageCoefficient:G4}, Ith偏移={cal.ThresholdOffset:G4})。");
      context.Log(
          $"算法输入结果：上游 LIV={data.Result.LivResults.Count} 组 (Ith={latestIth?.ToString("F3") ?? "无"}, 校准后={calibratedIth?.ToString("F3") ?? "无"}), "
          + $"OSA点={data.Result.OsaPoints.Count}, 计划Vf点数={vfPoints.Count}。");

      // 3. 演示如何按配置点计划读取补偿配置并写入带线性补偿的结果（仅当尚未有真实测量点时输出示范说明）
      foreach (var point in vfPoints)
      {
         cancellationToken.ThrowIfCancellationRequested();
         var condition = point.Configuration<CustomConditionItem>();
         var rawVoltage = 1.85; // 实际算法中由 LIV 原始曲线插值或实测得到
         var compensatedPreview = condition.Compensation.Apply(rawVoltage);
         context.Log($"Vf 计划点[{point.Name}]：目标设定={condition.Value}, 线性补偿(k={condition.Compensation.Gain}, b={condition.Compensation.Offset}) 示例 {rawVoltage} -> {compensatedPreview:F4} V。");

         // 实机接入写入示例：RecordPoint 会自动对实现 ICompensatedMeteringResult 的 VfPoint 应用一次线性补偿
         // data.RecordPoint(r => r.VfPoints, point, new VfPoint { Voltage = rawVoltage });
      }
   }
}
