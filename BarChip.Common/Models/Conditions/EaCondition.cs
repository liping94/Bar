using System.Collections.ObjectModel;
using BarChip.Common.Serialization;
using Newtonsoft.Json;

namespace BarChip.Common.Models.Conditions;

public enum EaScanMode { Continuous, Pulse }

/// <summary>
/// 工位 EA 测试条件，随当前测试型号统一保存。
/// </summary>
public sealed class EaCondition : TestConditionConfiguration, IConditionValidatable
{
   /// <inheritdoc />
   public IEnumerable<ConditionValidationIssue> ValidateCondition(int? index = null)
   {
      if (!SoaBias.IsValid)
         yield return new("EA", "TestBiasInvalid",
            index is { } i ? $"EA {i} 的 SOA 偏置无效。" : "EA 的 SOA 偏置无效。", ConditionIndex: index);
      if (Points is null)
      {
         yield return new("EA", "", "EA 测点集合不能为空。", ConditionIndex: index);
         yield break;
      }
      var ids = new HashSet<Guid>();
      foreach (var point in Points)
         if (point is null || point.PointId == Guid.Empty || !ids.Add(point.PointId))
            yield return new("EA", "", "EA 测点包含空点、空身份或重复身份。", ConditionIndex: index);
      foreach (var point in Points)
         if (point is not null && GetPointIssue(point) is { } issue)
            yield return new("EA", issue.MessageKey, $"EA 测点 {point.Name} 的配置无效（{issue.Field}）。",
               ConditionIndex: index, Field: issue.Field, TargetName: point.Name);
   }
   [JsonProperty(Required = Required.DisallowNull)]
   public BiasCondition SoaBias { get; set; } = new();
   [JsonIgnore]
   public int PointCount => Points.Count;

   /// <summary>复制条件时给副本中的点分配新标识，同时重建功率点引用。</summary>
   public EaCondition Duplicate()
   {
      var copy = ConfigurationSnapshot.Capture(this);
      var ids = copy.Points.ToDictionary(point => point.PointId, _ => Guid.NewGuid());
      foreach (var point in copy.Points)
      {
         point.PointId = ids[point.PointId];
         point.ReferenceId = Remap(point.ReferenceId);
         point.OtherPointId = Remap(point.OtherPointId);
      }
      return copy;

      Guid? Remap(Guid? id) => id is { } key && ids.TryGetValue(key, out var replacement) ? replacement : null;
   }

   /// <summary>EA 曲线是否采集。仪器定点配置单独保存。</summary>
   [DataField("ScanEnabled", "EaPointScanEnable")]
   public bool ScanEnabled { get; set => SetProperty(ref field, value); } = true;

   /// <summary>有序测试点，名称和顺序可以修改，功率引用始终按身份解析。</summary>
   public ObservableCollection<EaPointCondition> Points { get; set; } = [];

   public (string Field, string MessageKey)? GetPointIssue(EaPointCondition point)
   {
      if (string.IsNullOrWhiteSpace(point.Name))
         return (nameof(point.Name), "IrVrPointNameRequired");
      if (Points.Any(other => other.PointId != point.PointId
            && string.Equals(other.Name?.Trim(), point.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
         return (nameof(point.Name), "EaPointNameDuplicate");
      if (!Enum.IsDefined(typeof(EaPointKind), point.Kind))
         return (nameof(point.Kind), "EaPointInvalidType");
      if (point.Kind != EaPointKind.Po && IsPointReferenced(point.PointId))
         return (nameof(point.Kind), "EaPointTypeReferenced");
      if (point.UsesVoltage && !double.IsFinite(point.Voltage))
         return (nameof(point.Voltage), "IrVrFiniteValue");
      if (point.UsesTarget)
      {
         if (!double.IsFinite(point.Target) || point.Target < 0 || (point.Kind == EaPointKind.Vm && point.Target == 0))
            return (nameof(point.Target), point.Kind == EaPointKind.Vm ? "EaPointPositivePower" : "EaPointNonNegativeAttenuation");
         if (!Enum.IsDefined(typeof(EaCrossing), point.Crossing))
            return (nameof(point.Crossing), "EaPointInvalidCrossing");
      }
      if (point.UsesReference && !IsPowerPoint(point.ReferenceId, point.PointId))
         return (nameof(point.ReferenceId), "EaPointSelectPower");
      if (point.UsesPair && !IsPowerPoint(point.OtherPointId, point.PointId))
         return (nameof(point.OtherPointId), "EaPointSelectPower");
      if (point.UsesPair && point.ReferenceId == point.OtherPointId)
         return (nameof(point.OtherPointId), "EaPointDifferentPower");
      if (point.Kind == EaPointKind.Dem)
      {
         if (!double.IsFinite(point.StartVoltage))
            return (nameof(point.StartVoltage), "IrVrFiniteValue");
         if (!double.IsFinite(point.EndVoltage) || point.StartVoltage >= point.EndVoltage)
            return (nameof(point.EndVoltage), "EaPointRangeError");
         if (!double.IsFinite(point.DeltaVoltage) || point.DeltaVoltage <= 0)
            return (nameof(point.DeltaVoltage), "EaPointDeltaError");
      }
      return null;
   }

   public bool IsPointReferenced(Guid pointId) => Points.Any(point => point.PointId != pointId && point.References(pointId));

   private bool IsPowerPoint(Guid? pointId, Guid excludedId) => pointId is { } id && id != excludedId
      && Points.Any(point => point.PointId == id && point.Kind == EaPointKind.Po);

   public void ValidatePoints()
   {
      if (ValidateCondition().FirstOrDefault(issue => issue.MessageKey != "TestBiasInvalid") is { } issue)
         throw new InvalidOperationException(issue.FallbackMessage);
   }

   /// <summary>
   /// 电流档位引用。
   /// </summary>
   public InstrumentRange? CurrentRangeSelection { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(EaCurrentRange)); } }
   /// <summary>
   /// 扫描起始电压。
   /// </summary>
   [DataField("StartVoltage", "UiStartVoltage", Unit = "V")]
   public double StartVoltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 扫描步进电压。
   /// </summary>
   [DataField("StepVoltage", "UiVoltageStep", Unit = "V")]
   public double StepVoltage { get; set => SetProperty(ref field, value); } = -0.05;
   /// <summary>
   /// 扫描终止电压。
   /// </summary>
   [DataField("EndVoltage", "UiEndVoltage", Unit = "V")]
   public double EndVoltage { get; set => SetProperty(ref field, value); } = -5;
   /// <summary>
   /// 连续输出周期。
   /// </summary>
   [DataField("ContinuousPeriod", "SoaPeriod", Unit = "μs")]
   public double ContinuousPeriod { get; set => SetProperty(ref field, value); } = 1000;
   /// <summary>
   /// 采样延迟。
   /// </summary>
   [DataField("SamplingDelay", "CalSamplingDelay", Unit = "μs")]
   public double SamplingDelay { get; set => SetProperty(ref field, value); } = 500;
   /// <summary>
   /// 积分时间。
   /// </summary>
   [DataField("IntegrationTime", "CalIntegrationTime", Unit = "μs")]
   public double IntegrationTime { get; set => SetProperty(ref field, value); } = 200;
   /// <summary>
   /// 脉冲宽度。
   /// </summary>
   [DataField("PulseWidth", "UiPulseWidth", Unit = "μs")]
   public double PulseWidth { get; set => SetProperty(ref field, value); } = 200;
   /// <summary>
   /// 脉冲周期。
   /// </summary>
   [DataField("PulsePeriod", "UiPulseScanPeriod", Unit = "μs")]
   public double PulsePeriod { get; set => SetProperty(ref field, value); } = 2000;
   /// <summary>
   /// 激光器驱动电流。
   /// </summary>
   [DataField("LdCurrent", "UiLDCurrent", Unit = "mA")]
   public double LdCurrent { get; set => SetProperty(ref field, value); } = 50;
   /// <summary>
   /// EA 电流量程。
   /// </summary>
   [JsonIgnore] public string EaCurrentRange => CurrentRangeSelection?.DisplayText ?? "";
   

   /// <summary>
   /// 扫描方式。
   /// </summary>
   [DataField("ScanMode", "UiTimingMode")]
   public EaScanMode ScanMode
   {
      get;
      set
      {
         if (!SetProperty(ref field, value)) return;
         RaisePropertyChanged(nameof(IsContinuous));
         RaisePropertyChanged(nameof(IsPulse));
      }
   }

   /// <summary>
   /// 是否使用连续扫描。
   /// </summary>
   [JsonIgnore] public bool IsContinuous => ScanMode == EaScanMode.Continuous;
   /// <summary>
   /// 是否使用脉冲扫描。
   /// </summary>
   [JsonIgnore] public bool IsPulse => ScanMode == EaScanMode.Pulse;
}
