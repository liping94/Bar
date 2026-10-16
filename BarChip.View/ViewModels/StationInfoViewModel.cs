
using BarChip.View.Models;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public partial class StationInfoViewModel : BindableBase, IDialogResultable<StationInfoBase?>
{
   // 只有点击确定才返回草稿，关闭或取消时保持为空。
   public StationInfoBase? Result
   {
      get;
      set => SetProperty(ref field, value);
   } = new();

   public Action? CloseAction { get; set; }


   [RelayCommand]
   private void Close()
   {
      Result = null;
      CloseAction?.Invoke();
   }

   [RelayCommand]
   private void Sure()
   {
      CloseAction?.Invoke();
   }

}
