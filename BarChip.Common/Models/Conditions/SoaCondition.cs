using System.Collections.ObjectModel;
using Newtonsoft.Json;

namespace BarChip.Common.Models.Conditions;

public enum SoaRangeBasis { Current, Power }
public enum SoaAlgorithm { Ln, SeRatio, Polynomial, Derivative, TwoPoint, Linear }

/// <summary>SOA 条件按工位保存，电流以 mA、时序以 μs、EA 偏置以 V 为单位。</summary>
public sealed class SoaCondition
{
    public bool Enabled { get; set; } = true;
    public double? StartCurrent { get; set; } = 0;
    public double? EndCurrent { get; set; } = 80;
    public double? StepCurrent { get; set; } = 1;
    public LivTimingMode TimingMode { get; set; } = LivTimingMode.Continuous;
    public double? ContinuousPeriod { get; set; } = 2000;
    public double? PulseWidth { get; set; } = 200;
    public double? PulsePeriod { get; set; } = 2000;
    public double? LdCurrent { get; set; } = 0;
    public InstrumentRange? CurrentRange { get; set; }
    public bool EaBiased { get; set; } = true;
    public double? EaVoltage { get; set; } = 20;
    public SoaCalculationCondition Linearity { get; set; } = new() { Algorithm = SoaAlgorithm.Ln };
    public SoaCalculationCondition Kink { get; set; } = new() { Algorithm = SoaAlgorithm.Polynomial };
    public SoaCalculationCondition Resistance { get; set; } = new() { Algorithm = SoaAlgorithm.TwoPoint, CurrentStart = 20 };

    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<SoaPointCondition> Points { get; set; } = [];
    public int NextPointIndex { get; set; } = 1;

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
        if (Enabled && (!HasValidCurrentSweep() || !HasValidTiming() || !IsNonnegative(LdCurrent)
            || (EaBiased && !IsFinite(EaVoltage)))) return "SoaInvalidScan";
        if (Linearity?.IsValid(SoaAlgorithm.Ln, SoaAlgorithm.SeRatio) != true
            || Kink?.IsValid(SoaAlgorithm.Polynomial, SoaAlgorithm.Derivative) != true
            || Resistance?.IsValid(SoaAlgorithm.TwoPoint, SoaAlgorithm.Linear) != true) return "SoaInvalidCalculation";

        var numbers = new HashSet<int>();
        if (NextPointIndex < 1 || Points is null || Points.Any(point => point is null || point.Index < 1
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

public sealed class SoaPointCondition
{
    // 删除任意行均不重排其余输出编号。
    public int Index { get; set; }
    public double? Current { get; set; }
}
