using BarChip.View.Services.Devices;
using BarChip.Hardware.Abstractions;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using BarChip.View.Conditions;
using Instrument.Models;
using AppContext = BarChip.View.Store.AppContext;
using BarChip.Common.Models.Conditions;
using BarChip.Language;
using BarChip.Share.Localization;
using BarChip.Share.Uc;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;
using HandyControl.Tools.Extension;
using Prism.Mvvm;
using BarChip.View.Views;

namespace BarChip.View.ViewModels;

public partial class TestConditionViewModel : SourceRangeConditionViewModel
{
   private readonly AppContext _context;
   /// <summary>
   /// 初始化 TestConditionViewModel 实例。
   /// </summary>
   /// <param name="context">应用型号与测试参数上下文。</param>
   /// <param name="hardware">硬件访问服务。</param>
   public TestConditionViewModel(AppContext context, HardwareService? hardware = null) : base(context, hardware) => _context = context;
   private LivCondition? _observed;
   /// <summary>
   /// 配置参数。
   /// </summary>
   public LivCondition? Parameters => Station?.LivCondition;

   public ObservableCollection<LivEaScanRowViewModel> EaScans { get; } = [];
   public IReadOnlyList<SoaOption<bool>> EaModes { get; } = [new(false, "SoaFloating"), new(true, "LivEaFixedBias")];


   [RelayCommand]
   private Task AddEaScanAsync() => ShowEaScanEditorAsync(null);



   [RelayCommand]
   private Task EditEaScanAsync(LivEaScanRowViewModel? row) => ShowEaScanEditorAsync(row);

   private async Task ShowEaScanEditorAsync(LivEaScanRowViewModel? row)
   {
      var parameters = Parameters;
      if (parameters is null || row is null) return;

      var editor = new LivEaScanEditorViewModel(row?.Settings ?? new LivEaScanCondition());
      var titleKey = row is null ? "LivEaNewScan" : "LivEaEditScan";
      var dialog = new EaScanEditorDialogView
      {
         DataContext = new EaScanEditorDialogViewModel(editor, EaModes, titleKey)
      };
      if (!await Dialog.Show(dialog, "HomePage").GetResultAsync<bool>() || !ReferenceEquals(Parameters, parameters)) return;

      var settings = editor.CreateSettings();
      if (row is not null)
      {
         if (!EaScans.Contains(row)) return;
         row.ReplaceSettings(settings);
      }
      else
      {
         EaScans.Add(new(settings));
      }
      SaveEaScanOrder();
   }

   [RelayCommand]
   private void MoveEaScanUp(LivEaScanRowViewModel? row) => MoveEaScan(row, -1);

   [RelayCommand]
   private void MoveEaScanDown(LivEaScanRowViewModel? row) => MoveEaScan(row, 1);

   private void MoveEaScan(LivEaScanRowViewModel? row, int offset)
   {
      if (row is null) return;
      var index = EaScans.IndexOf(row);
      var target = index + offset;
      if (index < 0 || target < 0 || target >= EaScans.Count) return;
      EaScans.Move(index, target);
      SaveEaScanOrder();
   }

   [RelayCommand]
   private void DeleteEaScan(LivEaScanRowViewModel? row)
   {
      if (row is null || !EaScans.Contains(row)) return;
      Growl.Ask(new GrowlInfo
      {
         Token = GrowlHost.Token,
         Message = LangService.Instance.Format("LivEaDeleteScanPrompt", row.Position),
         ConfirmStr = LangService.Instance.GetValue("CsvTemplateDelete"),
         CancelStr = LangService.Instance.GetValue("DbCancel"),
         ActionBeforeClose = confirmed =>
         {
            if (confirmed && EaScans.Remove(row))
            {
               SaveEaScanOrder();
            }
            return true;
         }
      });
   }

   private void SaveEaScanOrder()
   {
      if (Parameters is not { } parameters) return;
      parameters.EaScans = EaScans.Select(row => row.Settings).ToList();
      RefreshEaScanPositions();
      NotifyEaScansChanged();
   }

   private void RefreshEaScanPositions()
   {
      for (var index = 0; index < EaScans.Count; index++)
      {
         var row = EaScans[index];
         row.Position = index + 1;
         row.CanMoveUp = index > 0;
         row.CanMoveDown = index < EaScans.Count - 1;
      }
      AddEaScanCommand.NotifyCanExecuteChanged();
   }

   private void NotifyEaScansChanged() => ParametersChanged(this, new(nameof(LivCondition.EaScans)));

   protected override StationSourceRole GetSourceRole(SourceRangeRole role) => SourceRangeSelections.GetLivSourceRole(role);
   protected override IReadOnlyList<SourceRangeRole> UsedRoles =>
      [SourceRangeRole.Current, SourceRangeRole.Voltage, SourceRangeRole.Power, SourceRangeRole.Backlight];
   /// <summary>
   /// 获取当前条件引用的档位。
   /// </summary>
   /// <param name="role">档位所属的物理量角色。</param>
   /// <returns>匹配的档位引用；没有可用档位时为 null。</returns>
   protected override InstrumentRange? GetRange(SourceRangeRole role) => role switch
   {
      SourceRangeRole.Current => Parameters?.CurrentRange,
      SourceRangeRole.Voltage => Parameters?.VoltageRange,
      SourceRangeRole.Power => Parameters?.PowerRange,
      SourceRangeRole.Backlight => Parameters?.BacklightRange,
      _ => null
   };
   /// <summary>
   /// 更新当前选择的档位或显示范围。
   /// </summary>
   /// <param name="role">档位所属的物理量角色。</param>
   /// <param name="range">档位或数值范围。</param>
   protected override void SetRange(SourceRangeRole role, InstrumentRange range)
   {
      if (Parameters is not { } p) return;
      switch (role)
      {
         case SourceRangeRole.Current: p.CurrentRange = range; break;
         case SourceRangeRole.Voltage: p.VoltageRange = range; break;
         case SourceRangeRole.Power: p.PowerRange = range; break;
         case SourceRangeRole.Backlight: p.BacklightRange = range; break;
      }
   }

   /// <summary>
   /// 在工位切换后加载该工位的配置。
   /// </summary>
   /// <param name="station">工位。</param>
   protected override void OnStationChanged(StationCondition? station)
   {
      if (_observed is not null)
         PropertyChangedEventManager.RemoveHandler(_observed, ParametersChanged, "");
      if (station is not null) station.LivCondition ??= new LivCondition();
      _observed = station?.LivCondition;
      if (_observed is not null)
         PropertyChangedEventManager.AddHandler(_observed, ParametersChanged, "");
      EaScans.Clear();
      if (_observed is not null)
         foreach (var scan in _observed.EaScans) EaScans.Add(new(scan));
      RefreshEaScanPositions();
      RaisePropertyChanged(nameof(Parameters));
      RefreshSourceRanges();
   }

   /// <summary>
   /// 在测试参数修改后同步引用并标记草稿。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void ParametersChanged(object? sender, PropertyChangedEventArgs e)
   {
      if (_context.IsSynchronizingSourceRanges) return;
      if (Station is { } station && e.PropertyName is not (nameof(LivCondition.IsPulse) or nameof(LivCondition.IsContinuous)))
         _context.NotifyStationConfigurationChanged(station.Id);
   }
}

/// <summary>表格只显示已确认的扫描条件。</summary>
public sealed class LivEaScanRowViewModel(LivEaScanCondition settings) : LocalizedBindableBase
{
   internal LivEaScanCondition Settings { get; private set; } = settings;
   public int Position { get; internal set => SetProperty(ref field, value); }
   public bool CanMoveUp { get; internal set => SetProperty(ref field, value); }
   public bool CanMoveDown { get; internal set => SetProperty(ref field, value); }

   [LocalizedProperty]
   public string EnabledText => LangService.Instance.GetValue(Settings.Enabled ? "UiYes" : "UiNo");

   [LocalizedProperty]
   public string EaModeText => LangService.Instance.GetValue(Settings.EaBiased ? "LivEaFixedBias" : "SoaFloating");

   public string VoltageText => Settings.EaBiased && Settings.EaVoltage is { } voltage
      ? voltage.ToString("G", CultureInfo.CurrentCulture) : "—";

   internal void ReplaceSettings(LivEaScanCondition value)
   {
      Settings = value;
      RaisePropertyChanged(nameof(EnabledText));
      RaisePropertyChanged(nameof(EaModeText));
      RaisePropertyChanged(nameof(VoltageText));
   }
}

/// <summary>弹窗内独立编辑，确认后再写入工位配置。</summary>
public sealed class LivEaScanEditorViewModel(LivEaScanCondition initial) : BindableBase
{
   public bool Enabled
   {
      get;
      set
      {
         if (SetProperty(ref field, value)) RefreshValidation();
      }
   } = initial.Enabled;

   public bool EaBiased
   {
      get;
      set
      {
         if (SetProperty(ref field, value)) RefreshValidation();
      }
   } = initial.EaBiased;

   public string VoltageText
   {
      get;
      set
      {
         if (SetProperty(ref field, value)) RefreshValidation();
      }
   } = initial.EaVoltage?.ToString("G", CultureInfo.CurrentCulture) ?? "";

   private double? ParsedVoltage => double.TryParse(VoltageText, NumberStyles.Float, CultureInfo.CurrentCulture, out var voltage)
      && double.IsFinite(voltage) ? voltage : null;

   public bool HasVoltageError => EaBiased && (Enabled || !string.IsNullOrWhiteSpace(VoltageText)) && ParsedVoltage is null;
   public bool CanApply => !HasVoltageError;

   internal LivEaScanCondition CreateSettings() => new()
   {
      Enabled = Enabled,
      EaBiased = EaBiased,
      EaVoltage = ParsedVoltage ?? (EaBiased ? null : initial.EaVoltage)
   };

   private void RefreshValidation()
   {
      RaisePropertyChanged(nameof(HasVoltageError));
      RaisePropertyChanged(nameof(CanApply));
   }
}
