using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public partial class AboutUsViewModel : BindableBase,IDialogResultable<bool>
{
   public bool Result { get; set; }
   public Action? CloseAction { get; set; }

   [RelayCommand]
   private void Sure()
   {
      Result = true;
      CloseAction?.Invoke();
   }

   [RelayCommand]
   private void Cancel()
   {
      CloseAction?.Invoke();
   }
}