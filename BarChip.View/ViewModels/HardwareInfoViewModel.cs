using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public partial class HardwareInfoViewModel : BindableBase, IDialogResultable<HardwareCreationViewModel?>
{
   /// <summary>
   /// 操作结果。
   /// </summary>
   public HardwareCreationViewModel? Result { get; set => SetProperty(ref field, value); } = new();
   /// <summary>
   /// 错误说明。
   /// </summary>
   public string ErrorMessage { get; private set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 关闭窗口的回调。
   /// </summary>
   public Action? CloseAction { get; set; }
   /// <summary>
   /// 取消设备编辑并关闭对话框。
   /// </summary>
   [RelayCommand]
   private void Close() { Result = null; CloseAction?.Invoke(); }
   /// <summary>
   /// 确认当前输入并关闭对话框。
   /// </summary>
   [RelayCommand]
   private void Sure()
   {
      if (string.IsNullOrWhiteSpace(Result?.Name)) { ErrorMessage = Language.LangService.Instance.GetValue("UiEnterADeviceName"); return; }
      if (Result.UsesModelCatalog && !Result.Models.Contains(Result.SelectedModel))
      {
         ErrorMessage = Language.LangService.Instance.GetValue(Result.Models.Count == 0
            ? "UiNoRegisteredHardwareModels" : "UiChooseRegisteredHardwareModel");
         return;
      }
      Result.Name = Result.Name.Trim();
      CloseAction?.Invoke();
   }
}
