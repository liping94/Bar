using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;

namespace ViewModule.ViewModels;

public partial class HardwareViewModel : BindableBase
{
   public bool PopupExpanded
   {
      get;
      set => SetProperty(ref field, value);
   }

   [RelayCommand]
   private void AddControlCommand()
   {

   }
}