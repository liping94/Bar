using BarChip.Common.Serialization;
using Newtonsoft.Json;

namespace BarChip.Common.Models.Conditions;

public enum LivTimingMode { Pulse, Continuous }

/// <summary>一组 LIV 的 LD 加电、联动偏置和计量条件。</summary>
public sealed class LivCondition : TestConditionConfiguration, IConditionValidatable
{
   /// <inheritdoc />
   public IEnumerable<ConditionValidationIssue> ValidateCondition(int? index = null)
   {
      if (!EaBias.IsValid || !SoaBias.IsValid)
         yield return new("LIV", "TestBiasInvalid",
            index is { } i ? $"LIV {i} 的偏置条件无效。" : "LIV 的偏置条件无效。", ConditionIndex: index);
   }
   [JsonProperty(Required = Required.DisallowNull)]
   public BiasCondition EaBias { get; set; } = new();
   [JsonProperty(Required = Required.DisallowNull)]
   public BiasCondition SoaBias { get; set; } = new();
   [JsonProperty(Required = Required.DisallowNull)]
   public Condition Metering { get; set => SetProperty(ref field, value); } = new();

   [JsonIgnore]
   public int PointCount => Metering.Items?.Sum(group => group.ConditionItems.Count) ?? 0;

   /// <summary>复制条件时给副本中的计量点分配新标识。</summary>
   public LivCondition Duplicate()
   {
      var copy = ConfigurationSnapshot.Capture(this);
      foreach (var point in (copy.Metering.Items ?? []).SelectMany(group => group.ConditionItems))
         point.PointId = Guid.NewGuid();
      return copy;
   }

   /// <summary>
   /// 扫描起始电流。
   /// </summary>
   [DataField("StartCurrent", "UiStartCurrent", Unit = "mA")]
   public double StartCurrent { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 扫描终止电流。
   /// </summary>
   [DataField("EndCurrent", "UiEndCurrent", Unit = "mA")]
   public double EndCurrent { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 扫描电流步长。
   /// </summary>
   [DataField("StepCurrent", "UiCurrentStep", Unit = "mA")]
   public double StepCurrent { get; set => SetProperty(ref field, value); } = 1;
   /// <summary>
   /// 监测光电二极管的反向偏置电压。
   /// </summary>
   public double MpdReverseVoltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 脉冲宽度。
   /// </summary>
   [DataField("PulseWidth", "UiPulseWidth", Unit = "μs")]
   public double PulseWidth { get; set => SetProperty(ref field, value); } = 100;
   /// <summary>
   /// 脉冲周期。
   /// </summary>
   [DataField("PulsePeriod", "UiPulseScanPeriod", Unit = "μs")]
   public double PulsePeriod { get; set => SetProperty(ref field, value); } = 1000;
   /// <summary>
   /// 连续输出周期。
   /// </summary>
   [DataField("ContinuousPeriod", "SoaPeriod", Unit = "μs")]
   public double ContinuousPeriod { get; set => SetProperty(ref field, value); } = 1000;
   /// <summary>
   /// 当前档位或数值范围。
   /// </summary>
   public InstrumentRange? CurrentRange { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 电压档位。
   /// </summary>
   public InstrumentRange? VoltageRange { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 前光探测电流档位，由工位的前光测量源表提供。
   /// </summary>
   public InstrumentRange? PowerRange { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 背光探测电流档位，由工位的背光测量源表提供。
   /// </summary>
   public InstrumentRange? BacklightRange { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 工作电流测量的采样延迟。
   /// </summary>
   public double IoSamplingDelay { get; set => SetProperty(ref field, value); } = 120;
   /// <summary>
   /// 正向电压测量的采样延迟。
   /// </summary>
   public double VfSamplingDelay { get; set => SetProperty(ref field, value); } = 120;
   /// <summary>
   /// 光功率测量采样延迟。
   /// </summary>
   public double PoSamplingDelay { get; set => SetProperty(ref field, value); } = 120;
   /// <summary>
   /// 电流测量的采样延迟。
   /// </summary>
   public double ImSamplingDelay { get; set => SetProperty(ref field, value); } = 120;
   /// <summary>
   /// 积分时间。
   /// </summary>
   public double IntegrationTime { get; set => SetProperty(ref field, value); } = 50;
   /// <summary>
   /// 采样时序模式。
   /// </summary>
   [DataField("TimingMode", "UiTimingMode")]
   public LivTimingMode TimingMode
   {
      get;
      set
      {
         if (!SetProperty(ref field, value)) return;
         RaisePropertyChanged(nameof(IsPulse));
         RaisePropertyChanged(nameof(IsContinuous));
      }
   }
   /// <summary>
   /// 是否使用脉冲扫描。
   /// </summary>
   [JsonIgnore] public bool IsPulse => TimingMode == LivTimingMode.Pulse;
   /// <summary>
   /// 是否使用连续扫描。
   /// </summary>
   [JsonIgnore] public bool IsContinuous => TimingMode == LivTimingMode.Continuous;
}
