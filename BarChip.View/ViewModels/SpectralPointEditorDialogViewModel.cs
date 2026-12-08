using BarChip.Common.Models.Conditions;
using BarChip.Language;
using BarChip.Share.Localization;
using BarChip.View.ViewModels.Metering;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Spectrometer.Implements;

namespace BarChip.View.ViewModels;

public sealed partial class SpectralPointEditorDialogViewModel : LocalizedBindableBase, IDialogResultable<bool>
{
   public SpectralPointEditorDialogViewModel(MeteringPointViewModel editingPoint, bool isAddingPoint, Type? driverType)
   {
      EditingPoint = editingPoint;
      IsAddingPoint = isAddingPoint;
      ShowSensitivityMode = driverType != typeof(Ms9740);
      ShowVideoBandwidth = driverType != typeof(Aq6370) && driverType != typeof(Cy6362D) && driverType != typeof(Ae8600);
   }

   public MeteringPointViewModel EditingPoint { get; }
   public SpectralPointCondition Parameters => (SpectralPointCondition)EditingPoint.Model;
   public bool IsAddingPoint { get; }
   public IReadOnlyList<SoaOption<SpectralEaBiasMode>> EaBiasModes { get; } =
   [
      new(SpectralEaBiasMode.Off, "UiOsaEaBiasOff"),
      new(SpectralEaBiasMode.Voltage, "TestBiasVoltage"),
      new(SpectralEaBiasMode.Current, "SoaCurrent")
   ];
   public bool ShowSensitivityMode { get; }
   public bool ShowVideoBandwidth { get; }
   public SpectralEaBiasMode EaBiasMode
   {
      get => Parameters.EaBiasMode;
      set
      {
         if (Parameters.EaBiasMode == value) return;
         Parameters.EaBiasMode = value;
         RaisePropertyChanged();
         RaisePropertyChanged(nameof(EaBiasValue));
         RaisePropertyChanged(nameof(EaBiasUnit));
         RaisePropertyChanged(nameof(IsEaBiasActive));
      }
   }
   public double EaBiasValue
   {
      // 一个常驻输入框按模式读写不同字段，切换时保留两种设定值。
      get => EaBiasMode switch
      {
         SpectralEaBiasMode.Voltage => Parameters.EaVoltage,
         SpectralEaBiasMode.Current => Parameters.EaCurrent,
         _ => 0
      };
      set
      {
         if (EaBiasMode == SpectralEaBiasMode.Voltage) Parameters.EaVoltage = value;
         else if (EaBiasMode == SpectralEaBiasMode.Current) Parameters.EaCurrent = value;
         RaisePropertyChanged();
      }
   }
   public string EaBiasUnit => EaBiasMode switch
   {
      SpectralEaBiasMode.Voltage => "V",
      SpectralEaBiasMode.Current => "mA",
      _ => string.Empty
   };
   public bool IsEaBiasActive => EaBiasMode != SpectralEaBiasMode.Off;
   public IReadOnlyList<KeyValuePair<SpectralSensitivityMode, string>> SensitivityModes { get; } =
   [
      new(SpectralSensitivityMode.NormalHold, "NHLD"),
      new(SpectralSensitivityMode.NormalAuto, "NAUT"),
      new(SpectralSensitivityMode.Mid, "MID"),
      new(SpectralSensitivityMode.High1, "HIGH1"),
      new(SpectralSensitivityMode.High2, "HIGH2"),
      new(SpectralSensitivityMode.High3, "HIGH3"),
      new(SpectralSensitivityMode.Normal, "NORMAL")
   ];
   public IReadOnlyList<int> VideoBandwidths => Ms9740.SupportedVideoBandwidthsHz;
   public bool Result { get; set; }
   public Action? CloseAction { get; set; }

   [LocalizedProperty]
   public string SensitivityLabel => LangService.Instance.GetValue((ShowSensitivityMode, ShowVideoBandwidth) switch
   {
      (true, false) => "UiOsaSensitivityMode",
      (false, true) => "UiOsaVideoBandwidth",
      _ => "UiOsaSensitivity"
   });

   [LocalizedProperty]
   public string Title
   {
      get
      {
         var language = LangService.Instance;
         var action = language.GetValue(IsAddingPoint ? "UiAdd" : "UiEdit2");
         return $"{action} {EditingPoint.Name}";
      }
   }

   [RelayCommand]
   private void Confirm()
   {
      Result = true;
      CloseAction?.Invoke();
   }

   [RelayCommand]
   private void Cancel() => CloseAction?.Invoke();
}
