using Newtonsoft.Json;
using Prism.Mvvm;

namespace BarChip.View.Conditions;

public enum LivTimingMode { Pulse, Continuous }

/// <summary>
/// 工位 LD 参数；沿用现有 LivCondition 保存位置，不启动设备操作。
/// </summary>
public class LivCondition : BindableBase
{
   /// <summary>
   /// 所选源表在工位绑定中的键。
   /// </summary>
   public string SourceDeviceKey { get; set => SetProperty(ref field, value); } = "smu1";
   /// <summary>
   /// 扫描起始电流。
   /// </summary>
   public double StartCurrent { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 扫描终止电流。
   /// </summary>
   public double EndCurrent { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 扫描电流步长。
   /// </summary>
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
