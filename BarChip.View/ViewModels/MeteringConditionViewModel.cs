using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.View.Enums;
using BarChip.View.Uc.UcMetering.ViewModels;
using BarChip.View.ViewModels.Metering;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using System.ComponentModel;
using BarChip.Share.Localization;

namespace BarChip.View.ViewModels;

/// <summary>计量点工作台；复用原有条件类型、算法选项和工位保存入口。</summary>
public partial class MeteringConditionViewModel(Action changed) : LocalizedBindableBase
{
   public ObservableCollection<MeteringGroupViewModel> Groups { get; } = [];

   public bool HasGroups => Groups.Count > 0;

   public MeteringGroupViewModel? SelectedGroup
   {
      get;
      set
      {
         var previous = field;
         if (!SetProperty(ref field, value)) return;
         if (previous is not null)
            PropertyChangedEventManager.RemoveHandler(previous, SelectedPointChanged, nameof(MeteringGroupViewModel.SelectedPoint));
         if (value is not null)
            PropertyChangedEventManager.AddHandler(value, SelectedPointChanged, nameof(MeteringGroupViewModel.SelectedPoint));
         IsAddMenuOpen = false;
         RefreshPointEditor();
      }
   }

   public bool IsAddMenuOpen
   {
      get;
      set => SetProperty(ref field, value);
   }

   public bool IsPointEditorOpen => SelectedGroup?.SelectedPoint is not null;

   private void SelectedPointChanged(object? sender, PropertyChangedEventArgs args) => RefreshPointEditor();

   private void RefreshPointEditor()
   {
      RaisePropertyChanged(nameof(IsPointEditorOpen));
      ClosePointEditorCommand.NotifyCanExecuteChanged();
   }

   internal void Load(Condition? condition)
   {
      var previousType = SelectedGroup?.Condition.Type;
      SelectedGroup = null;
      foreach (var group in Groups)
         group.Dispose();
      Groups.Clear();

      if (condition is not null)
      {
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
         SelectedGroup = Groups.FirstOrDefault(group => group.Condition.Type == previousType)
            ?? Groups.FirstOrDefault(group => group.Count > 0) ?? Groups[0];
      }
      RaisePropertyChanged(nameof(HasGroups));
   }

   private void AddGroup(CalcBaseViewModel editor, string titleKey, string symbol, string? pointNamePrefix = null)
      => Groups.Add(new(editor, titleKey, symbol, pointNamePrefix, changed) { SelectedPoint = null });

   private static string Text(string key) => Language.LangService.Instance.GetValue(key);

   [RelayCommand]
   private void ToggleAddMenu() => IsAddMenuOpen = HasGroups && !IsAddMenuOpen;

   [RelayCommand]
   private void AddPoint(AddFunItem? mode)
   {
      IsAddMenuOpen = false;
      if (mode is null || SelectedGroup is not { } group || !group.Modes.Contains(mode)) return;
      group.Add(mode);
   }

   // 清除行选择，使收起后再次点击同一行也能打开属性栏。
   [RelayCommand(CanExecute = nameof(IsPointEditorOpen))]
   internal void ClosePointEditor()
   {
      if (SelectedGroup is { } group)
         group.SelectedPoint = null;
   }

   [RelayCommand]
   private void DeletePoint(MeteringPointViewModel? point)
   {
      if (point is null || SelectedGroup is not { } group || point.Group != group) return;
      group.Remove(point);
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
