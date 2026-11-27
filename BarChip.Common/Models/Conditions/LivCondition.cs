using Newtonsoft.Json;

namespace BarChip.Common.Models.Conditions;

public enum LivTimingMode { Pulse, Continuous }

/// <summary>一轮完整 LIV 扫描期间使用的 EA 条件。</summary>
public sealed class LivEaScanCondition
{
   public bool Enabled { get; set; } = true;
   public bool EaBiased { get; set; }
   public double? EaVoltage { get; set; }

   public bool HasValidVoltage() => !Enabled || !EaBiased || EaVoltage is { } voltage && double.IsFinite(voltage);
}

/// <summary>
/// 工位 LD 参数；沿用现有 LivCondition 保存位置，不启动设备操作。
/// </summary>
public class LivCondition : ObservableConfiguration
{
   public const int MaxEaScans = 5;

   /// <summary>按编辑顺序保存。跳过停用的行，空列表执行一次常规 LIV。</summary>
   public List<LivEaScanCondition> EaScans { get; set; } = [];

   public LivEaScanCondition[] GetEnabledEaScans() => EaScans.Where(scan => scan.Enabled).ToArray();

   public string? GetEaScanValidationError()
   {
      if (EaScans.Count > MaxEaScans) return "LivEaScanLimit";
      return EaScans.All(scan => scan.HasValidVoltage()) ? null : "LivEaInvalidVoltage";
   }

   /// <summary>
   /// 所选源表在工位绑定中的键。
   /// </summary>
   public string SourceDeviceKey { get; set => SetProperty(ref field, value); } = "smu1";
   /// <summary>
   /// 扫描起始电流。
   /// </summary>
   [CsvTemplateField("UiStartCurrent", Id = "StartCurrent", Unit = "mA")]
   public double StartCurrent { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 扫描终止电流。
   /// </summary>
   [CsvTemplateField("UiEndCurrent", Id = "EndCurrent", Unit = "mA")]
   public double EndCurrent { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 扫描电流步长。
   /// </summary>
   [CsvTemplateField("UiCurrentStep", Id = "StepCurrent", Unit = "mA")]
   public double StepCurrent { get; set => SetProperty(ref field, value); } = 1;
   /// <summary>
   /// 监测光电二极管的反向偏置电压。
   /// </summary>
   public double MpdReverseVoltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 脉冲宽度。
   /// </summary>
   public double PulseWidth { get; set => SetProperty(ref field, value); } = 100;
   /// <summary>
   /// 脉冲周期。
   /// </summary>
   public double PulsePeriod { get; set => SetProperty(ref field, value); } = 1000;
   /// <summary>
   /// 连续输出周期。
   /// </summary>
   public double ContinuousPeriod { get; set => SetProperty(ref field, value); } = 1000;
   /// <summary>
   /// 当前档位或数值范围。
   /// </summary>
   public InstrumentRange? CurrentRange { get; set => SetProperty(ref field, value); } = new(1, "A");
   /// <summary>
   /// 电压档位。
   /// </summary>
   public InstrumentRange? VoltageRange { get; set => SetProperty(ref field, value); } = new(10, "V");
   /// <summary>
   /// 光功率档位。
   /// </summary>
   public InstrumentRange? PowerRange { get; set => SetProperty(ref field, value); } = new(10, "mA");
   /// <summary>
   /// 背光量程。
   /// </summary>
   public InstrumentRange? BacklightRange { get; set => SetProperty(ref field, value); } = new(10, "mA");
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
