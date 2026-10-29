using Newtonsoft.Json;
using Prism.Mvvm;

namespace BarChip.View.Conditions;

public enum EaScanMode { Continuous, Pulse }

/// <summary>
/// 工位 EA 测试条件，随当前测试型号统一保存。
/// </summary>
public class EaCondition : BindableBase
{
   /// <summary>
   /// 所选源表在工位绑定中的键。
   /// </summary>
   public string SourceDeviceKey { get; set => SetProperty(ref field, value); } = "smu1";
   /// <summary>
   /// 前光功率档位引用。
   /// </summary>
   [JsonProperty(Order = 20)] public InstrumentRange? FrontRangeSelection { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 背光功率档位引用。
   /// </summary>
   [JsonProperty(Order = 20)] public InstrumentRange? BackRangeSelection { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 电流档位引用。
   /// </summary>
   [JsonProperty(Order = 20)] public InstrumentRange? CurrentRangeSelection { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 扫描起始电压。
   /// </summary>
   public double StartVoltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 扫描步进电压。
   /// </summary>
   public double StepVoltage { get; set => SetProperty(ref field, value); } = -0.05;
   /// <summary>
   /// 扫描终止电压。
   /// </summary>
   public double EndVoltage { get; set => SetProperty(ref field, value); } = -5;
   /// <summary>
   /// 连续输出周期。
   /// </summary>
   public double ContinuousPeriod { get; set => SetProperty(ref field, value); } = 1000;
   /// <summary>
   /// 采样延迟。
   /// </summary>
   public double SamplingDelay { get; set => SetProperty(ref field, value); } = 500;
   /// <summary>
   /// 积分时间。
   /// </summary>
   public double IntegrationTime { get; set => SetProperty(ref field, value); } = 200;
   /// <summary>
   /// 脉冲宽度。
   /// </summary>
   public double PulseWidth { get; set => SetProperty(ref field, value); } = 200;
   /// <summary>
   /// 脉冲周期。
   /// </summary>
   public double PulsePeriod { get; set => SetProperty(ref field, value); } = 2000;
   /// <summary>
   /// 激光器驱动电流。
   /// </summary>
   public double LdCurrent { get; set => SetProperty(ref field, value); } = 50;
   /// <summary>
   /// 前光功率量程。
   /// </summary>
   public string FrontPowerRange { get; set { if (SetProperty(ref field, value)) FrontRangeSelection = null; } } = "10 μA";
   /// <summary>
   /// 背光功率量程。
   /// </summary>
   public string BackPowerRange { get; set { if (SetProperty(ref field, value)) BackRangeSelection = null; } } = "100 μA";
   /// <summary>
   /// EA 电流量程。
   /// </summary>
   public string EaCurrentRange { get; set { if (SetProperty(ref field, value)) CurrentRangeSelection = null; } } = "100 mA";
   

   /// <summary>
   /// 扫描方式。
   /// </summary>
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
