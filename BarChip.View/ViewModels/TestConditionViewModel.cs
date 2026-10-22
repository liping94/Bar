using System.ComponentModel;
using System.Windows;
using BarChip.View.Conditions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public class TestConditionViewModel : StationPageViewModel
{
   private readonly AppContext _context;
   public TestConditionViewModel(AppContext context) : base(context) => _context = context;
   private LivCondition? _observed;
   public LivCondition? Parameters => Station?.LivCondition;

   protected override void OnStationChanged(StationCondition? station)
   {
      if (_observed is not null)
         PropertyChangedEventManager.RemoveHandler(_observed, ParametersChanged, "");
      if (station is not null) station.LivCondition ??= new LivCondition();
      _observed = station?.LivCondition;
      if (_observed is not null)
         PropertyChangedEventManager.AddHandler(_observed, ParametersChanged, "");
      RaisePropertyChanged(nameof(Parameters));
   }

   private void ParametersChanged(object? sender, PropertyChangedEventArgs e)
   {
      if (Station is { } station && e.PropertyName is not (nameof(LivCondition.IsPulse) or nameof(LivCondition.IsContinuous)))
         _context.NotifyStationConfigurationChanged(station.Id);
   }
}
