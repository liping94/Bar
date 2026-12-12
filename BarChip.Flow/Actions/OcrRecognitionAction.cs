using BarChip.Flow.Operation;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction(ActionId, ActionName, Display = "OCR字符识别", Icon = "Ocr", SupportsScript = true, Availability = FlowActionAvailability.Demonstration)]

public class OcrRecognitionAction : IFlowAction

{
   public const string ActionId = "cor-rec";
   private const string ActionName = "OCR识别";
   public string Name => ActionName;
   public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      await context.WaitIfPausedAsync(cancellationToken);
      cancellationToken.ThrowIfCancellationRequested();
      var data = context.GetData<OperationRunData>();
      data.Result.ChipNo = "12";
      context.Log("[模拟] OCR 字符识别结果：ChipNo 12。");
   }
}
