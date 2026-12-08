using BarChip.Common.Models;
using BarChip.Common.Models.Csv;
using BarChip.Flow.Export;
using BarChip.Flow.Operation;
using BarChip.Flow.Runtime;
using FileOperation.Csv;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction(Id, "CSV 数据导出", Display = "当前任务完成一根 Bar 的测试和结束处理后，按已保存模板导出一次 CSV。生产运行时不参与逐颗 Chip 循环。",
   Icon = "CsvExport", SingleSuccessOutput = true, DeferredAfterBar = true)]
public sealed class CsvExportAction(ICsvReportExporter exporter, ProductionResultStore resultStore) : BaseAction, IDeferredBarAction
{
   public const string Id = "builtin.csv-export";
   public override string Name => "CSV 数据导出";

   /// <summary>通过流程上下文调用时，宿主提供已完成的轮次、启动时编译的模板和文件公共信息。</summary>
   public sealed record RunData(BarTestRun Run, CsvDocumentTemplate Template, CsvFileInfo FileInfo);

   public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      cancellationToken.ThrowIfCancellationRequested();
      if (!Enable) return;
      if (context.GetData<object>() is not RunData data)
         throw new InvalidOperationException("CSV 数据导出需要已完成的 Bar 轮次、导出模板和文件信息。");

      var path = await ExportRoundAsync(data.Run, data.Template, data.FileInfo, cancellationToken).ConfigureAwait(false);
      context.Log($"CSV 已导出：{path}");
   }

   /// <summary>
   /// 整根 Bar 完成后按统一延迟动作契约导出 CSV 报告。
   /// </summary>
   public async Task<string?> ExecuteAfterBarAsync(BarCompletionContext context, CancellationToken cancellationToken)
   {
      var template = context.Get<CsvDocumentTemplate>()
         ?? throw new InvalidOperationException("CSV 数据导出缺少已编译的导出模板。");
      var fileInfo = context.Get<CsvFileInfo>()
         ?? throw new InvalidOperationException("CSV 数据导出缺少文件公共信息。");
      return await ExportRoundAsync(context.Run, template, fileInfo, cancellationToken).ConfigureAwait(false);
   }

   /// <summary>生产收尾入口。读取一根 Bar 本轮已提交的结果，按模板生成一份 CSV 并返回本地路径。</summary>
   public async Task<string> ExportRoundAsync(BarTestRun run, CsvDocumentTemplate template, CsvFileInfo fileInfo,
      CancellationToken cancellationToken)
   {
      cancellationToken.ThrowIfCancellationRequested();

      // 1. 生产流程先调用 FinishAsync。它确认本轮每颗 Chip 都在所有计划工位提交了结果，
      //    然后记录结束时间并把轮次置为 Completed。只有完整轮次才能导出整根 Bar 的报告。
      if (run.State != BarTestRunState.Completed)
         throw new InvalidOperationException("测试轮次完成后才能导出整根 Bar 的 CSV。");

      // 2. 按轮次 ID 从 SQLite 读取一根 Bar 的所有工位结果。复测和同时运行的其他 Bar
      //    各有自己的轮次 ID。本轮内，Chip 编号和工位 ID 共同定位一条结果。
      var committedResults = await resultStore.ResultsAsync(run.Id, cancellationToken).ConfigureAwait(false);
      var resultsByChipAndStation = committedResults.ToDictionary(result => (result.ChipNumber, result.StationId));

      // 3. 按本轮的 Chip 和工位计划组装数据。每颗 Chip 创建一条记录，记录中携带各工位的结果。
      //    例如 Chip 7 在常温和高温工位的两条 ResultItem 会放进同一个 CsvChipRecord。
      var records = new List<CsvChipRecord>(run.ExpectedChips.Count);
      foreach (var chip in run.ExpectedChips)
      {
         cancellationToken.ThrowIfCancellationRequested();
         var stationResults = new List<CsvStationResult>(run.ExpectedStations.Count);
         foreach (var station in run.ExpectedStations)
         {
            if (!resultsByChipAndStation.TryGetValue((chip.ChipNumber, station.StationId), out var result))
               throw new InvalidOperationException($"轮次 {run.Id} 缺少 Chip {chip.ChipNumber} 在工位“{station.StationName}”的结果。");

            stationResults.Add(new CsvStationResult(station.StationId, result));
         }

         var chipInfo = new CsvChipInfo { ChipNumber = chip.ChipNumber, SlotNumber = run.SlotNumber };
         records.Add(new CsvChipRecord(chipInfo, stationResults));
      }

      // 4. 产品、批次、型号等来自任务启动时的公共信息。为当前 Bar 单独补上编号和时间，
      //    供文件开头和文件级字段取值。使用 with 创建副本，允许其他 Bar 复用公共信息。
      var reportFile = fileInfo with
      {
         BarId = run.BarNo,
         BarName = run.BarNo,
         TestStartTime = run.StartedAt,
         TestEndTime = run.EndedAt,
         ExportTime = DateTimeOffset.Now
      };

      // 5. CsvReportData 捕获结果快照。导出器根据模板逐列取值，例如按 StationId 找常温工位，
      //    在 Result.OsaPoints 中按 PointId 找测点，再读取 CenterWavelength。
      //    表头、列顺序、小数位、文件开头和分隔符都来自已编译模板，缺测的单元格留空。
      var report = new CsvReportData(reportFile, records);
      return await exporter.ExportAsync(template, report, cancellationToken).ConfigureAwait(false);
   }
}
