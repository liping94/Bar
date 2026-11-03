using BarChip.View.Enums;

namespace BarChip.View.ViewModels.Operation;

/// <summary>
/// 初始化 OperationBarStageViewModel 实例。
/// </summary>
/// <param name="stationId">工位的稳定标识。</param>
/// <param name="name">名称。</param>
public sealed class OperationBarStageViewModel(Guid stationId, string name) : Share.Localization.LocalizedBindableBase
{
   /// <summary>
   /// 工位的稳定标识。
   /// </summary>
   public Guid StationId { get; } = stationId;
   /// <summary>
   /// 名称。
   /// </summary>
   public string Name { get; } = name;
   /// <summary>
   /// 已完成测试的芯片数量。
   /// </summary>
   public int CompletedChips { get; internal set => SetProperty(ref field, value); }
   /// <summary>
   /// 运行状态。
   /// </summary>
   public OperationState State { get; internal set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(StatusText)); } }
   /// <summary>
   /// 结束节点是否执行完成。
   /// </summary>
   public bool EndCompleted { get; internal set => SetProperty(ref field, value); }
   /// <summary>
   /// 状态说明文本。
   /// </summary>
   [Language.LocalizedProperty] public string StatusText => State switch
   {
      OperationState.EndedEarly => "提前结束",
      OperationState.Running => Language.LangService.Instance.GetValue("UiTesting"), OperationState.Paused => Language.LangService.Instance.GetValue("UiPaused"), OperationState.Stopping => Language.LangService.Instance.GetValue("UiStopping"),
      OperationState.Completed => Language.LangService.Instance.GetValue("UiCompleted2"), OperationState.Interrupted => Language.LangService.Instance.GetValue("UiInterrupted"), OperationState.Failed => Language.LangService.Instance.GetValue("UiFault"),
      OperationState.Queued => Language.LangService.Instance.GetValue("UiWaiting"), _ => Language.LangService.Instance.GetValue("UiPending")
   };
}
