using FlowEngine;

namespace BarChip.Flow.Actions;

/// <summary>
/// 上传mes系统
/// </summary>
[FlowAction(ActionId,"上传Mes",Display = "数据上传Mes系统",SupportsScript = true,Icon = "Mes",Availability = FlowActionAvailability.Demonstration)]
public class UploadMesAction : BaseAction
{

   public const string ActionId = "builtin.upload.mes";

   public override string Name => "Mes上传";
   public override Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      throw new NotImplementedException();
   }
}