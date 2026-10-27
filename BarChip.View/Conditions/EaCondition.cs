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
   /// EA Vm1 指标对应的光功率。
   /// </summary>
   public double EaVm1Power { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA Vm2 指标对应的光功率。
   /// </summary>
   public double EaVm2Power { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA Vm3 指标对应的光功率。
   /// </summary>
   public double EaVm3Power { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA Vm4 指标对应的光功率。
   /// </summary>
   public double EaVm4Power { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA Vx1 指标对应的光功率。
   /// </summary>
   public double EaVx1Power { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA Vx2 指标对应的光功率。
   /// </summary>
   public double EaVx2Power { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA Vx3 指标对应的光功率。
   /// </summary>
   public double EaVx3Power { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA Ipd1 指标对应的电压。
   /// </summary>
   public double EaIpd1Voltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA Ipd2 指标对应的电压。
   /// </summary>
   public double EaIpd2Voltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA Ipd3 指标对应的电压。
   /// </summary>
   public double EaIpd3Voltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA Ipd4 指标对应的电压。
   /// </summary>
   public double EaIpd4Voltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA Po1 指标对应的电压。
   /// </summary>
   public double EaPo1Voltage { get; set => SetProperty(ref field, value); } = -2;
   /// <summary>
   /// EA Po2 指标对应的电压。
   /// </summary>
   public double EaPo2Voltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA Po3 指标对应的电压。
   /// </summary>
   public double EaPo3Voltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA Po4 指标对应的电压。
   /// </summary>
   public double EaPo4Voltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA Pos 指标对应的电压。
   /// </summary>
   public double EaPosVoltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA 电流指标对应的电压。
   /// </summary>
   public double EaCurVoltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA 串联电阻计算对应的电压。
   /// </summary>
   public double EaRsVoltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA Dex1 指标对应的电压。
   /// </summary>
   public double EaDex1Voltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA Dex2 指标对应的电压。
   /// </summary>
   public double EaDex2Voltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA ER1 计算使用的低电压。
   /// </summary>
   public double EaEr1LowVoltage { get; set => SetProperty(ref field, value); } = -1;
   /// <summary>
   /// EA ER1 计算使用的高电压。
   /// </summary>
   public double EaEr1HighVoltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// EA ER2 计算使用的低电压。
   /// </summary>
   public double EaEr2LowVoltage { get; set => SetProperty(ref field, value); } = -1;
   /// <summary>
   /// EA ER2 计算使用的高电压。
   /// </summary>
   public double EaEr2HighVoltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// DEM 计算的起始电压。
   /// </summary>
   public double DemStartVoltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// DEM 计算的终止电压。
   /// </summary>
   public double DemEndVoltage { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 功率差计算使用的电压间隔。
   /// </summary>
   public double PowerDeltaVoltage { get; set => SetProperty(ref field, value); }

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
