using BarChip.Hardware;
using BarChip.View.Models;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public class HardwareCreationViewModel : BindableBase
{
   public string Name { get; set => SetProperty(ref field, value); } = "";

   public HardwareKind Kind
   {
      get;
      set
      {
         if (!SetProperty(ref field, value)) return;
         SelectedModel = null;
         RaisePropertyChanged(nameof(UsesModelCatalog));
         RaisePropertyChanged(nameof(Models));
      }
   }

   public bool UsesModelCatalog => Kind.UsesModelCatalog();
   public IReadOnlyList<HardwareModelDescriptor> Models => HardwareModelCatalog.BuiltIn.ForKind(Kind.ToStationKind());
   public HardwareModelDescriptor? SelectedModel
   {
      get;
      set
      {
         if (SetProperty(ref field, value))
            RaisePropertyChanged(nameof(SelectedSourceMeterModel));
      }
   }

   public HardwareModelDescriptor? SelectedSourceMeterModel => Kind == HardwareKind.SourceMeter ? SelectedModel : null;
}
