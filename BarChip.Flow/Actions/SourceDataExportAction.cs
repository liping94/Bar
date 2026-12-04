using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction(Id,"导出原始数据",Display = "导出原始数据",Icon = "SourceData", SupportsScript = true, Availability = FlowActionAvailability.Unimplemented)]
public sealed class SourceDataExportAction : BaseAction
{
   public const string Id = "builtin.csv-sourceData";
   public override string Name => "原始数据导出";
   public override Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
      => Task.CompletedTask;
}