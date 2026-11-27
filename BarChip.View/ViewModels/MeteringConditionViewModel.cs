using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Uc.UcMetering.ViewModels;
using BarChip.View.ViewModels.Metering;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>计量点工作台；复用原有条件类型、算法选项和工位保存入口。</summary>
public partial class MeteringConditionViewModel(AppContext context) : StationPageViewModel(context)
{
   public ObservableCollection<MeteringGroupViewModel> Groups { get; } = [];

   public bool HasGroups => Groups.Count > 0;

   public MeteringGroupViewModel? SelectedGroup
   {
      get;
      set
      {
         if (SetProperty(ref field, value))
            IsAddMenuOpen = false;
      }
   }

   public bool IsAddMenuOpen
   {
      get;
      set => SetProperty(ref field, value);
   }

   /// <summary>
   /// 在工位切换后加载该工位的配置。
   /// </summary>
   /// <param name="station">工位。</param>
   protected override void OnStationChanged(StationCondition? station)
   {
      var previousType = SelectedGroup?.Condition.Type;
      SelectedGroup = null;
      foreach (var group in Groups)
         group.Dispose();
      Groups.Clear();

      if (station is not null)
      {
         var condition = station.MeteringCondition ??= new Condition();
         condition.Items ??= [];
         // 逐项登记；中途配置异常时，基类清理页面也能释放已创建类别的订阅。
         AddGroup(new IthMeteringViewModel(condition.GetOrCreateCondition(DataType.Ith, Text("UiIthCalculation"))), "UiThresholdCurrent", "Ith");
         AddGroup(new RsMeteringViewModel(condition.GetOrCreateCondition(DataType.Rs, Text("UiRsCalculation"))), "MeteringResistance", "Rs");
         AddGroup(new SinglePointMeteringViewModel(condition.GetOrCreateCondition(DataType.RsTd, Text("MeteringRsTd"))), "MeteringRsTd", "Rs.Td", pointNamePrefix: "RS_TD");
         AddGroup(new IoMeteringViewModel(condition.GetOrCreateCondition(DataType.Io, Text("UiIoCurrentCalculation"))), "MeteringCurrent", "Io");
         AddGroup(new VoltageMeteringViewModel(condition.GetOrCreateCondition(DataType.Vf, Text("UiVfVoltageCalculation"))), "MeteringVoltage", "Vf");
         AddGroup(new RsMeteringViewModel(condition.GetOrCreateCondition(DataType.Se, Text("UiSECalculation"))), "MeteringSlope", "SE");
         AddGroup(new RsMeteringViewModel(condition.GetOrCreateCondition(DataType.PoKink, Text("UiFrontPowerKinkCalculation"))), "MeteringFrontKink", "Po.K");
         AddGroup(new RsMeteringViewModel(condition.GetOrCreateCondition(DataType.BpoKink, Text("UiBackPowerKinkCalculation"))), "MeteringBackKink", "Bp.K");
         AddGroup(new IoMeteringViewModel(condition.GetOrCreateCondition(DataType.Po, Text("UiFrontPowerCalculation"))), "CalFrontPower", "Po");
         AddGroup(new BackPowerViewModel(condition.GetOrCreateCondition(DataType.Bpo, Text("UiBackPowerCalculation"))), "CalBackPower", "Bpo");
         AddGroup(new SinglePointMeteringViewModel(condition.GetOrCreateCondition(DataType.Wpe, Text("MeteringWpe")), supportsPower: true), "MeteringWpe", "WPE", pointNamePrefix: "WPE");
         AddGroup(new SinglePointMeteringViewModel(condition.GetOrCreateCondition(DataType.PoBpoPer, Text("MeteringFrontBackPowerRatio"))), "MeteringFrontBackPowerRatio", "Po/Bpo");
         SelectedGroup = Groups.FirstOrDefault(group => group.Condition.Type == previousType) ?? Groups[0];
      }
      RaisePropertyChanged(nameof(HasGroups));
   }

   private void AddGroup(CalcBaseViewModel editor, string titleKey, string symbol, string? pointNamePrefix = null)
      => Groups.Add(new(editor, titleKey, symbol, pointNamePrefix, NotifyCompensationChanged));

   private void NotifyCompensationChanged()
   {
      if (Station is { } station)
         Context.NotifyStationConfigurationChanged(station.Id);
   }

   private static string Text(string key) => Language.LangService.Instance.GetValue(key);

   [RelayCommand]
   private void ToggleAddMenu() => IsAddMenuOpen = HasGroups && !IsAddMenuOpen;

   [RelayCommand]
   private void AddPoint(AddFunItem? mode)
   {
      if (mode is not null)
         SelectedGroup?.Add(mode);
      IsAddMenuOpen = false;
   }

   [RelayCommand]
   private void DeletePoint(MeteringPointViewModel? point)
   {
      if (point is not null && point.Group == SelectedGroup)
         SelectedGroup?.Remove(point);
   }

   [RelayCommand]
   private void MoveUp(MeteringPointViewModel? point)
   {
      if (point is not null && point.Group == SelectedGroup)
         SelectedGroup?.Move(point, point.Index - 1);
   }

   [RelayCommand]
   private void MoveDown(MeteringPointViewModel? point)
   {
      if (point is not null && point.Group == SelectedGroup)
         SelectedGroup?.Move(point, point.Index + 1);
   }

}
