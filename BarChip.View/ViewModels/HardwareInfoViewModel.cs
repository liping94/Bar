using BarChip.View.Models;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public class HardwareCreationInfo : BindableBase
{
   public string Name { get; set => SetProperty(ref field, value); } = "";
   public HardwareKind Kind { get; set => SetProperty(ref field, value); }
}

public partial class HardwareInfoViewModel : BindableBase, IDialogResultable<HardwareCreationInfo?>
{
   public HardwareCreationInfo? Result { get; set => SetProperty(ref field, value); } = new();
   public string ErrorMessage { get; private set => SetProperty(ref field, value); } = "";
   public Action? CloseAction { get; set; }
   [RelayCommand]
   private void Close() { Result = null; CloseAction?.Invoke(); }
   [RelayCommand]
   private void Sure()
   {
      if (string.IsNullOrWhiteSpace(Result?.Name)) { ErrorMessage = "请输入设备名称。"; return; }
      Result.Name = Result.Name.Trim();
      CloseAction?.Invoke();
   }
}
