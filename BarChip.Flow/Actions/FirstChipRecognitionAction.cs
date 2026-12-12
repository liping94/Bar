using BarChip.Flow.Operation;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction(ActionId, ActionName, Display = "Bar条中首颗Chip识别与定位操作", Icon = "FirstChip",SupportsScript = true,Availability = FlowActionAvailability.Demonstration)]
public class FirstChipRecognitionAction(OcrRecognitionAction ocrRecognition) : BaseAction
{
   public const string ActionId = "first-chip";
   private const string ActionName = "首颗识别";
   public override string Name => ActionName;

   [FlowParameter("Bar模式", DefaultValue = FirstChipBarMode.Continuous, Required = true, Order = 1)]
   public FirstChipBarMode BarMode { get; set; } = FirstChipBarMode.Continuous;


   [FlowParameter("Bar条中间空芯片个数", DefaultValue = 0, Minimum = 0, Order = 3,
      VisibleWhen = nameof(BarMode), VisibleWhenValue = nameof(FirstChipBarMode.MultiSegment))]
   public int MiddleEmptyChipCount { get; set; }

   [FlowParameter("每段Bar的芯片个数", DefaultValue = 0, Minimum = 0, Order = 4,
      VisibleWhen = nameof(BarMode), VisibleWhenValue = nameof(FirstChipBarMode.MultiSegment))]
   public int ChipsPerSegment { get; set; }

   [FlowParameter("Chip编号范围起始", DefaultValue = 0, Minimum = 0, Order = 5,
      VisibleWhen = nameof(BarMode), VisibleWhenValue = nameof(FirstChipBarMode.MultiSegment))]
   public int ChipNumberRangeStart { get; set; }

   [FlowParameter("Chip编号范围结束", DefaultValue = 0, Minimum = 0, Order = 6,
      VisibleWhen = nameof(BarMode), VisibleWhenValue = nameof(FirstChipBarMode.MultiSegment))]
   public int ChipNumberRangeEnd { get; set; }

   /// <summary>
   /// 当前如果是连续bar模式 则每根bar只执行一次 否则每次都执行
   /// </summary>
   private bool _skip = false;

   public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      await context.WaitIfPausedAsync(cancellationToken);
      await ocrRecognition.ExecuteAsync(context, cancellationToken);
      if (_skip || !Enable)
         return;
      _skip = BarMode == FirstChipBarMode.Continuous;
      var data = context.GetData<OperationRunData>();
   }
}

public enum FirstChipBarMode
{
   [System.ComponentModel.Description("连续")]
   Continuous,
   [System.ComponentModel.Description("多段")]
   MultiSegment
}



