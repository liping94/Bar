using Newtonsoft.Json;
using Prism.Mvvm;

namespace BarChip.View.Conditions;

public enum LivTimingMode { Pulse, Continuous }

/// <summary>工位 LD 参数；沿用现有 LivCondition 保存位置，不启动设备操作。</summary>
public class LivCondition : BindableBase
{
   public double StartCurrent { get; set => SetProperty(ref field, value); }
   public double EndCurrent { get; set => SetProperty(ref field, value); }
   public double StepCurrent { get; set => SetProperty(ref field, value); } = 1;
   public double MpdReverseVoltage { get; set => SetProperty(ref field, value); }
   public double PulseWidth { get; set => SetProperty(ref field, value); } = 100;
   public double PulsePeriod { get; set => SetProperty(ref field, value); } = 1000;
   public double ContinuousPeriod { get; set => SetProperty(ref field, value); } = 1000;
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
   [JsonIgnore] public bool IsPulse => TimingMode == LivTimingMode.Pulse;
   [JsonIgnore] public bool IsContinuous => TimingMode == LivTimingMode.Continuous;
}
