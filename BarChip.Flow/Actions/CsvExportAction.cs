using BarChip.Flow.Operation;
using BarChip.Flow.Runtime;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction(Id, "CSV 数据导出", Display = "当前任务完成一根 Bar 的测试和结束处理后，按已保存模板导出一次 CSV。生产运行时不参与逐颗 Chip 循环。", Icon = "CsvExport")]
public sealed class CsvExportAction(Export.ICsvReportExporter exporter) : BaseAction
{
   public const string Id = "builtin.csv-export";
   public override string Name => "CSV 数据导出";

   public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      cancellationToken.ThrowIfCancellationRequested();
      if (!Enable) return;
      // 编辑器默认使用 FlowDebugData；没有生产物料时给出明确入口提示。
      if (context.GetData<object>() is not OperationRunData { CsvTemplate: { } template, CsvReport: { } report })
         throw new InvalidOperationException("数据导出需要任务完成后的模板和结果，请从生产页面启动测试。");
      var path = await exporter.ExportAsync(template, report, cancellationToken).ConfigureAwait(false);
      context.Log($"CSV 已导出：{path}");
   }
}
