using System.IO;
using BarChip.Common.Models;
using BarChip.Flow.Extensions;
using BarChip.Flow.Operation;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction(Id, "导出原始数据", Display = "导出原始数据", Icon = "SourceData", SupportsScript = true, Availability = FlowActionAvailability.Demonstration)]
public sealed class SourceDataExportAction : BaseAction
{
   public const string Id = "builtin.csv-sourceData";
   public override string Name => "原始数据导出";

   /// <summary>
   /// 演示在 Action 中读取当前 Chip 原始结果数据、曲线键和系统级上下文，并说明如何导出原始数据与图表图片。
   /// </summary>
   public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      await context.WaitIfPausedAsync(cancellationToken);
      cancellationToken.ThrowIfCancellationRequested();
      if (!Enable) return;

      var data = context.GetData<OperationRunData>();
      var plan = context.TryGetCommonSettings<ITestPlanSettings>();
      var machine = context.TryGetCommonSettings<IMachineTestConfiguration>()?.MachineTestSettings;

      context.Log(
          $"原始数据导出示例：轮次={data.TestRunId:N}, 工位={data.StationName}, Bar={data.BarName}, Chip={data.ChipNumber}/{data.ChipCount}, "
          + $"产品={data.Product ?? "-"}, 批次={data.Batch ?? "-"}, 晶圆={data.Wafer ?? "-"}, "
          + $"规格颗数={plan?.ChipsPerBar ?? data.ChipCount}, 市电={machine?.LineFrequencyHz ?? 50} Hz。");
      context.Log(
          $"当前可导出明细：LIV={data.Result.LivResults.Count}, OSA={data.Result.OsaPoints.Count}, "
          + $"Vf={data.Result.VfPoints.Count}, 波长差={data.Result.WavelengthDifferences.Count}, 图表目标数={data.ChartImageTargets.Count}。");
   }

   /// <summary>
   /// 扩展实机导出示例：若需读取系统「数据存储目录」(DataStorageSettings) 或按 Key 解析自定义路径：
   /// 1. 在 Action / 脚本中可直接调用 <c>context.ResolveFilePath("liv_raw", ensureDirectory: true)</c> 获取解析后的路径；
   /// 2. 在后台服务中可通过构造函数注入 <c>IFilePathTemplateService</c>（由 App 组合根绑定到 <c>AppContext.DataStorage.ReadAsync</c>）。
   /// </summary>
   private static void ExportRawSnapshotExample(OperationRunData data, string rootDirectory)
   {
      var chipDir = Path.Combine(rootDirectory, data.BarName, $"Chip_{data.ChipNumber:D3}");
      Directory.CreateDirectory(chipDir);
      // 若当前 Chip 已有已采集图表，可直接调用 SaveChartImage 导出：
      // data.SaveChartImage(Path.Combine(chipDir, "liv.png"), chartName: "Liv曲线", width: 1200, height: 720, format: "png");
   }
}
