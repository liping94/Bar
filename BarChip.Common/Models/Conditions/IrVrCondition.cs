using System.Collections.ObjectModel;

namespace BarChip.Common.Models.Conditions;

public enum IrVrTestType { Ir, Vr }

public enum IrVrValidationError { IncompleteCondition, InvalidSweepStep, InvalidSweepTiming, InvalidFixedPoint }



/// <summary>工位的 IRVR 条件。Ir 的设定量为 V，Vr 的设定量为 μA。</summary>
public sealed class IrVrCondition : IConditionValidatable
{
    public IrVrScanCondition IrScan { get; set; } = new()
    {
        Start = -3, Step = 0.1, End = 3, Interval = 2000, Sampling = 1500, Integration = 300
    };

    public IrVrScanCondition VrScan { get; set; } = new()
    {
        Start = -100, Step = 1, End = 100, Interval = 2000, Sampling = 800, Integration = 500
    };

    /// <summary>集合顺序就是点位配置顺序。新工位从空列表开始。</summary>
    public ObservableCollection<IrVrPointCondition> Points { get; set; } = [];

    public bool HasPointName(IrVrTestType type, string? name, IrVrPointCondition? except = null)
        => Points.Any(point => !ReferenceEquals(point, except) && point.Type == type
            && string.Equals(point.Name?.Trim(), name?.Trim(), StringComparison.OrdinalIgnoreCase));

    public IrVrValidationError? GetValidationError()
    {
        if (IrScan is null || VrScan is null || Points is null)
            return IrVrValidationError.IncompleteCondition;

        if (!IrScan.IsStepValid || !VrScan.IsStepValid)
            return IrVrValidationError.InvalidSweepStep;
        if (!IrScan.HasValidTiming || !VrScan.HasValidTiming)
            return IrVrValidationError.InvalidSweepTiming;

        var ids = new HashSet<Guid>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var point in Points)
            if (point is null || point.PointId == Guid.Empty || !ids.Add(point.PointId)
                || !Enum.IsDefined(typeof(IrVrTestType), point.Type) || !double.IsFinite(point.Value)
                || string.IsNullOrWhiteSpace(point.Name) || !names.Add($"{point.Type}/{point.Name.Trim()}"))
                return IrVrValidationError.InvalidFixedPoint;
        return null;
    }

    /// <inheritdoc />
    public IEnumerable<ConditionValidationIssue> ValidateCondition(int? index = null)
    {
        if (GetValidationError() is not { } error) yield break;
        var message = error switch
        {
            IrVrValidationError.IncompleteCondition => "IRVR 条件的扫描或定点集合缺失。",
            IrVrValidationError.InvalidSweepStep => "IRVR 扫描步进应为非零值，且方向与起点到终点一致。",
            IrVrValidationError.InvalidSweepTiming => "IRVR 扫描时序必须为有限的非负数。",
            IrVrValidationError.InvalidFixedPoint => "IRVR 定点的名称、身份或设定值无效。",
            _ => "IRVR 条件无效。"
        };
        yield return new("IRVR", $"IrVr{error}", message);
    }

    public void Validate()
    {
        if (ValidateCondition().FirstOrDefault() is { } issue)
            throw new InvalidOperationException(issue.FallbackMessage);
    }
}

/// <summary>扫描轴的单位由所属的 Ir 或 Vr 条件决定，三个时序字段单位均为 μs。</summary>
public sealed class IrVrScanCondition : ObservableConfiguration
{
    public bool Enabled { get; set => SetProperty(ref field, value); }
    public double Start { get; set => SetProperty(ref field, value); }
    public double Step { get; set => SetProperty(ref field, value); }
    public double End { get; set => SetProperty(ref field, value); }
    public double Interval { get; set => SetProperty(ref field, value); }
    public double Sampling { get; set => SetProperty(ref field, value); }
    public double Integration { get; set => SetProperty(ref field, value); }
    public InstrumentRange? CurrentRange { get; set => SetProperty(ref field, value); }
    public InstrumentRange? VoltageRange { get; set => SetProperty(ref field, value); }

    internal bool HasValidTiming => IsTime(Interval) && IsTime(Sampling) && IsTime(Integration);

    [Newtonsoft.Json.JsonIgnore]
    public bool IsStepValid => double.IsFinite(Start) && double.IsFinite(Step) && double.IsFinite(End)
        && (!Enabled || Step > 0 && End > Start || Step < 0 && End < Start);

    private static bool IsTime(double value) => double.IsFinite(value) && value >= 0;
}

/// <summary>测量量随测试类型确定，配置只记录设定值和稳定点身份。</summary>
public sealed class IrVrPointCondition : PointConditionBase
{
    public IrVrTestType Type { get; set; }
    public double Value { get; set => Set(ref field, value); }
}
