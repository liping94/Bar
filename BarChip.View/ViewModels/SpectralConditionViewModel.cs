using BarChip.View.Conditions;
using BarChip.View.Uc.UcMetering.ViewModels;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public class SpectralConditionViewModel(AppContext context) : StationPageViewModel(context)
{
   public SpectralMeteringViewModel? SpectralMetering
   {
      get;
      set => SetProperty(ref field, value);
   }

   protected override void OnStationChanged(StationCondition? station)
   {
      if (station is null)
      {
         SpectralMetering = null;
         return;
      }

      var condition = station.SpectralCondition ??= new SpectralCondition();
      SpectralMetering = new SpectralMeteringViewModel(condition);
   }
}
