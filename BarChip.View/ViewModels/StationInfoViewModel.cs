
using BarChip.View.Models;
using BarChip.View.Services;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public partial class StationInfoViewModel : BindableBase, IDialogResultable<StationInfoBase?>, IDisposable
{
   // 只有点击确定才返回草稿，关闭或取消时保持为空。
   public StationInfoBase? Result
   {
      get;
      set => SetProperty(ref field, value);
   } = new();

   public Action? CloseAction { get; set; }

   public HardwarePickerViewModel? SourceMeter { get; private set => SetProperty(ref field, value); }
   public HardwarePickerViewModel? Spectrometer { get; private set => SetProperty(ref field, value); }
   public HardwarePickerViewModel? MotionController { get; private set => SetProperty(ref field, value); }
   public string ErrorMessage { get; private set => SetProperty(ref field, value); } = "";

   public void Initialize(StationInfoBase draft, HardwareService hardware)
   {
      Dispose();
      Result = draft;
      SourceMeter = new HardwarePickerViewModel(hardware, HardwareKind.SourceMeter);
      Spectrometer = new HardwarePickerViewModel(hardware, HardwareKind.Spectrometer);
      MotionController = new HardwarePickerViewModel(hardware, HardwareKind.MotionController);
      SourceMeter.Select(draft.SourceMeterId);
      Spectrometer.Select(draft.SpectrometerId);
      MotionController.Select(draft.MotionControllerId);
      ErrorMessage = "";
   }


   [RelayCommand]
   private void Close()
   {
      Result = null;
      Dispose();
      CloseAction?.Invoke();
   }

   [RelayCommand]
   private void Sure()
   {
      if (string.IsNullOrWhiteSpace(Result?.Description) || Result.Index < 0)
      {
         ErrorMessage = "请填写工位名称和有效索引。";
         return;
      }
      if (SourceMeter?.Selected.IsMissing == true || Spectrometer?.Selected.IsMissing == true || MotionController?.Selected.IsMissing == true)
      {
         ErrorMessage = "原设备已移除，请重新选择设备或选择“未选择”。";
         return;
      }
      Result.Description = Result.Description.Trim();
      Result.Prefix = Result.Prefix?.Trim() ?? "";
      if (SourceMeter is not null) Result.SourceMeterId = SourceMeter.Selected.Id;
      if (Spectrometer is not null) Result.SpectrometerId = Spectrometer.Selected.Id;
      if (MotionController is not null) Result.MotionControllerId = MotionController.Selected.Id;
      Dispose();
      CloseAction?.Invoke();
   }

   public void Dispose()
   {
      SourceMeter?.Dispose();
      Spectrometer?.Dispose();
      MotionController?.Dispose();
   }

}
