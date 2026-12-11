using System.Collections.ObjectModel;
using BarChip.View.Enums;

namespace BarChip.View.ViewModels.Operation;

/// <summary>
/// 初始化 OperationBarViewModel 实例。
/// </summary>
/// <param name="slot">料盒槽位。</param>
/// <param name="chipCount">芯片数量。</param>
/// <param name="box">料盒配置。</param>
/// <param name="magazinePosition">在上料盒中的行列号。</param>
public sealed class OperationBarViewModel(int slot, int chipCount, string box, (int Row, int Column) magazinePosition)
   : Share.Localization.LocalizedBindableBase
{
   /// <summary>
   /// 稳定标识。
   /// </summary>
   public Guid Id { get; init; } = Guid.NewGuid();
   public Guid CurrentRunId { get; internal set; }
   /// <summary>
   /// 料盒配置。
   /// </summary>
   public string Box { get; } = box;
   /// <summary>
   /// 料盒槽位号。
   /// </summary>
   public int SlotNumber { get; } = slot;
   /// <summary>在上料盒中的行列号，从左上角按 1 起算。</summary>
   public (int Row, int Column) MagazinePosition { get; } = magazinePosition;
   /// <summary>
   /// 槽位显示名称。
   /// </summary>
   public string SlotLabel => SlotNumber.ToString("00");
   /// <summary>
   /// 芯片数量。
   /// </summary>
   public int ChipCount { get; } = chipCount;
   /// <summary>
   /// 名称。
   /// </summary>
   public string Name { get; set => SetProperty(ref field, value); } = $"B{slot:000}";
   /// <summary>
   /// 是否选中。
   /// </summary>
   public bool IsSelected { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 是否页面已加载状态。
   /// </summary>
   public bool IsLoaded { get; set => SetProperty(ref field, value); } = true;
   /// <summary>
   /// 当前显示工位的标识。
   /// </summary>
   public Guid? DisplayStationId { get; internal set; }
   /// <summary>
   /// 当前显示结果所属的运行模式。
   /// </summary>
   public OperationMode Mode { get; internal set; }
   /// <summary>
   /// 运行状态。
   /// </summary>
   public OperationState State { get; internal set => SetProperty(ref field, value); }
   /// <summary>
   /// 状态说明文本。
   /// </summary>
   public string StatusText { get; internal set => SetProperty(ref field, value); } = Language.LangService.Instance.GetValue("UiPending");
   /// <summary>
   /// 执行进度。
   /// </summary>
   public double Progress { get; internal set => SetProperty(ref field, value); }
   /// <summary>
   /// 工位测试阶段集合。
   /// </summary>
   public ObservableCollection<OperationBarStageViewModel> Stages { get; } = new();
   /// <summary>
   /// 芯片记录集合。
   /// </summary>
   public ObservableCollection<OperationChipViewModel> Chips { get; } = new(Enumerable.Range(1, chipCount).Select(n => new OperationChipViewModel(n)));
   /// <summary>
   /// 已完成测试的芯片数量。
   /// </summary>
   public int CompletedChips => Chips.Count(c => c.Verdict is "OK" or "NG" or "未判定");
   /// <summary>
   /// 合格芯片数量。
   /// </summary>
   public int OkChips => Chips.Count(c => c.Verdict == "OK");
   /// <summary>
   /// 不合格芯片数量。
   /// </summary>
   public int NgChips => Chips.Count(c => c.Verdict == "NG");
   /// <summary>
   /// 芯片测量结果摘要。
   /// </summary>
   public string ChipSummary => $"OK {OkChips} · NG {NgChips} · {CompletedChips}/{ChipCount}";
   /// <summary>
   /// 刷新汇总数量。
   /// </summary>
   internal void RefreshTotals()
   {
      var stage = Mode == OperationMode.Independent ? Stages.FirstOrDefault(s => s.StationId == DisplayStationId) : null;
      foreach (var chip in Chips)
      {
         if (Mode == OperationMode.Independent)
            chip.Verdict = DisplayStationId is { } id && chip.Records.TryGetValue(id, out var record) ? record.Verdict : Language.LangService.Instance.GetValue("UiPending");
         else
         {
            // 依次测试只汇总当前轮次和本轮工位。
            var completed = 0;
            var hasNg = false;
            var allOk = true;
            foreach (var required in Stages)
            {
               if (!chip.Records.TryGetValue(required.StationId, out var record) || record.Result.TestRunId != CurrentRunId) continue;
               completed++;
               hasNg |= record.Verdict == "NG";
               allOk &= record.Verdict == "OK";
            }
            chip.Verdict = completed == 0 ? Language.LangService.Instance.GetValue("UiPending")
               : completed < Stages.Count ? Language.LangService.Instance.GetValue("UiPartiallyCompleted")
               : hasNg ? "NG" : allOk ? "OK" : "未判定";
         }
      }
      if (Mode == OperationMode.Independent)
      {
         State = stage?.State ?? OperationState.Idle;
         StatusText = stage?.StatusText ?? Language.LangService.Instance.GetValue("UiPending");
         Progress = 100d * (stage?.CompletedChips ?? 0) / ChipCount;
      }
      else
      {
         State = new[] { OperationState.Stopping, OperationState.Running, OperationState.Paused, OperationState.Queued,
            OperationState.Failed, OperationState.Interrupted, OperationState.EndedEarly }.FirstOrDefault(state => Stages.Any(s => s.State == state));
         if (State == OperationState.Idle && Stages.Count > 0 && Stages.All(s => s.State == OperationState.Completed)) State = OperationState.Completed;
         var active = Stages.FirstOrDefault(s => s.State == State);
         StatusText = State == OperationState.Completed ? Language.LangService.Instance.GetValue("UiAllStationsCompleted") : active is null ? Language.LangService.Instance.GetValue("UiPending")
            : State == OperationState.Running ? $"{active.Name} · {Stages.IndexOf(active) + 1}/{Stages.Count}" : active.StatusText;
         Progress = Stages.Count == 0 ? 0 : 100d * Stages.Sum(s => s.CompletedChips) / (Stages.Count * ChipCount);
      }
      RaisePropertyChanged(nameof(CompletedChips)); RaisePropertyChanged(nameof(OkChips));
      RaisePropertyChanged(nameof(NgChips)); RaisePropertyChanged(nameof(ChipSummary));
   }
}
