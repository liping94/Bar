using System.Collections.ObjectModel;
using BarChip.Common.Serialization;
using Newtonsoft.Json;

namespace BarChip.Common.Models.Conditions;

public enum SoaRangeBasis { Current, Power }
public enum SoaAlgorithm { Ln, SeRatio, Polynomial, Derivative, TwoPoint, Linear }

/// <summary>一组 SOA 的扫描、EA 偏置、计算条件和定点。</summary>
public sealed class SoaCondition : TestConditionConfiguration, IConditionValidatable
{
    /// <inheritdoc />
    public IEnumerable<ConditionValidationIssue> ValidateCondition(int? index = null)
    {
        if (GetValidationError() is not { } error) yield break;
        yield return new("SOA", error,
            index is { } i
                ? $"SOA {i} 包含无效的扫描、偏置、计算或定点配置。"
                : "SOA 包含无效的扫描、偏置、计算或定点配置。",
            ConditionIndex: index);
    }
    [DataField("Enabled", "SoaEnableScan")]
    public bool Enabled { get; set; } = true;
    [DataField("StartCurrent", "UiStartCurrent", Unit = "mA")]
    public double? StartCurrent { get; set; } = 0;
    [DataField("EndCurrent", "UiEndCurrent", Unit = "mA")]
    public double? EndCurrent { get; set; } = 80;
    [DataField("StepCurrent", "UiCurrentStep", Unit = "mA")]
    public double? StepCurrent { get; set; } = 1;
    [DataField("TimingMode", "UiTimingMode")]
    public LivTimingMode TimingMode { get; set; } = LivTimingMode.Continuous;
    [DataField("ContinuousPeriod", "SoaPeriod", Unit = "μs")]
    public double? ContinuousPeriod { get; set; } = 2000;
    [DataField("PulseWidth", "UiPulseWidth", Unit = "μs")]
    public double? PulseWidth { get; set; } = 200;
    [DataField("PulsePeriod", "UiPulseScanPeriod", Unit = "μs")]
    public double? PulsePeriod { get; set; } = 2000;
    [DataField("LdCurrent", "UiLDCurrent", Unit = "mA")]
    public double? LdCurrent { get; set; } = 0;
    public InstrumentRange? CurrentRange { get; set; }
    [JsonProperty(Required = Required.DisallowNull)]
    public BiasCondition EaBias { get; set; } = new();
    [JsonIgnore]
    public int PointCount => Points.Count;
    public SoaCalculationCondition Linearity { get; set; } = new() { Algorithm = SoaAlgorithm.Ln };
    public SoaCalculationCondition Kink { get; set; } = new() { Algorithm = SoaAlgorithm.Polynomial };
    public SoaCalculationCondition Resistance { get; set; } = new() { Algorithm = SoaAlgorithm.TwoPoint, CurrentStart = 20 };

    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<SoaPointCondition> Points { get; set; } = [];
    public int NextPointIndex { get; set; } = 1;

    /// <summary>复制条件时保留定点编号，给副本中的定点分配新标识。</summary>
    public SoaCondition Duplicate()
    {
        var copy = ConfigurationSnapshot.Capture(this);
        foreach (var point in copy.Points) point.PointId = Guid.NewGuid();
        return copy;
    }

    public bool HasValidCurrentSweep() => IsNonnegative(StartCurrent) && IsPositive(StepCurrent)
        && IsNonnegative(EndCurrent) && EndCurrent > StartCurrent;

    public bool HasValidTiming() => TimingMode switch
    {
        LivTimingMode.Continuous => IsPositive(ContinuousPeriod),
        LivTimingMode.Pulse => IsPositive(PulseWidth) && IsPositive(PulsePeriod) && PulsePeriod >= PulseWidth,
        _ => false
    };

    public string? GetValidationError()
    {
        if (!EaBias.IsValid) return "TestBiasInvalid";
        if (Enabled && (!HasValidCurrentSweep() || !HasValidTiming() || !IsNonnegative(LdCurrent))) return "SoaInvalidScan";
        if (Linearity?.IsValid(SoaAlgorithm.Ln, SoaAlgorithm.SeRatio) != true
            || Kink?.IsValid(SoaAlgorithm.Polynomial, SoaAlgorithm.Derivative) != true
            || Resistance?.IsValid(SoaAlgorithm.TwoPoint, SoaAlgorithm.Linear) != true) return "SoaInvalidCalculation";

        var numbers = new HashSet<int>();
        var ids = new HashSet<Guid>();
        if (NextPointIndex < 1 || Points is null || Points.Any(point => point is null
            || point.PointId == Guid.Empty || !ids.Add(point.PointId) || point.Index < 1
            || point.Index >= NextPointIndex || !numbers.Add(point.Index) || !IsNonnegative(point.Current)))
            return "SoaInvalidPoints";
        return null;
    }

    public static bool IsFinite(double? value) => value is double number && double.IsFinite(number);
    public static bool IsNonnegative(double? value) => IsFinite(value) && value >= 0;
    public static bool IsPositive(double? value) => IsFinite(value) && value > 0;
}

public sealed class SoaCalculationCondition
{
    public SoaAlgorithm Algorithm { get; set; }
    public SoaRangeBasis Basis { get; set; }
    public double? CurrentStart { get; set; } = 5;
    public double? CurrentEnd { get; set; } = 80;
    public double? PowerStart { get; set; } = 2;
    public double? PowerEnd { get; set; } = 10;

    internal bool IsValid(SoaAlgorithm first, SoaAlgorithm second)
    {
        if ((Algorithm != first && Algorithm != second) || !Enum.IsDefined(typeof(SoaRangeBasis), Basis)) return false;
        var (start, end) = Basis == SoaRangeBasis.Current ? (CurrentStart, CurrentEnd) : (PowerStart, PowerEnd);
        return SoaCondition.IsNonnegative(start) && SoaCondition.IsNonnegative(end) && end > start;
    }
}

public sealed class SoaPointCondition : PointConditionBase
{
    // 删除任意行均不重排其余输出编号。
    public int Index { get; set; }
    [DataField("Current", "SoaSpecifiedCurrent", Unit = "mA")]
    public double? Current { get; set; }
}
