using BarChip.Common.Enums;
using BarChip.Common.Serialization;
using Newtonsoft.Json;

namespace BarChip.Common.Models.Conditions;

public enum SpectralSensitivityMode { NormalHold, NormalAuto, Mid, High1, High2, High3, Normal }

public enum SpectralEaBiasMode { Off, Voltage, Current }

/// <summary>光谱测量点。工作参数覆盖值属于当前点，关闭开关时保留输入。</summary>
public sealed class SpectralPointCondition : CustomConditionItem
{
   public bool IthEnable { get; set => Set(ref field, value); }
   public bool UseCenterWavelength { get; set => Set(ref field, value); }
   public double CenterWavelength { get; set => Set(ref field, value); } = 1310;
   public bool UseSpan { get; set => Set(ref field, value); }
   public double Span { get; set => Set(ref field, value); } = 10;
   public bool UseResolution { get; set => Set(ref field, value); }
   public double Resolution { get; set => Set(ref field, value); } = 0.1;
   public bool UseSensitivity { get; set => Set(ref field, value); }
   public SpectralSensitivityMode Sensitivity { get; set => Set(ref field, value); } = SpectralSensitivityMode.NormalHold;
   /// <summary>使用视频带宽设置灵敏度的型号读取此值，单位 Hz。</summary>
   public int VideoBandwidthHz { get; set => Set(ref field, value); } = 1000;
   public SpectralEaBiasMode EaBiasMode { get; set => Set(ref field, value); }
   public double EaVoltage { get; set => Set(ref field, value); }
   public double EaCurrent { get; set => Set(ref field, value); }

   [JsonIgnore]
   public bool UsesIth => IthEnable && AddFunItem?.AddMode == FuncAddMode.SpecifiedCur;

   protected override bool UsesIthOffset => UsesIth;

   /// <summary>创建当前光谱测量点的独立深拷贝，用于弹窗编辑草稿。</summary>
   public SpectralPointCondition Clone() => ConfigurationSnapshot.Capture(this);
}
