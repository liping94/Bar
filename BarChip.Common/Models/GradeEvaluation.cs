namespace BarChip.Common.Models;

public enum GradeMatchStatus { Matched, NG, Conflict, InvalidResult }

/// <summary>保存判档当时的档位信息；修改配置不会改变历史结果。</summary>
public sealed record GradeInfo(int Number, string Name, string Color);
public sealed record GradeInterval(GradeInfo Grade, double Min, double Max);

public sealed record GradeMatchResult(int RuleNumber, GradeMetricTarget Target, string DisplayName,
    double? Value, GradeMatchStatus Status, IReadOnlyList<GradeInfo> Matches, string Message)
{
    public GradeInfo? Grade => Status == GradeMatchStatus.Matched ? Matches.Single() : null;
    public IReadOnlyList<GradeInterval> MatchedIntervals { get; init; } = Array.Empty<GradeInterval>();
}

/// <summary>一条属性规则的不可变快照，所有区间均为 [Min, Max)。</summary>
public sealed class GradeRuleDefinition
{
    public int RuleNumber { get; }
    public GradeMetricTarget Target { get; }
    public string DisplayName { get; }
    public IReadOnlyList<GradeInterval> Intervals { get; }

    public GradeRuleDefinition(int ruleNumber, GradeMetricTarget target, string displayName, IEnumerable<GradeInterval> intervals)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(intervals);
        var values = intervals.ToArray();
        if (values.Length == 0 || values.Any(i => i is null || i.Grade is null
            || !double.IsFinite(i.Min) || !double.IsFinite(i.Max) || i.Min >= i.Max)
            || values.Select(i => i.Grade.Number).Distinct().Count() != values.Length)
            throw new ArgumentException("档位范围必须非空、编号唯一，并满足有限数值 Min < Max。", nameof(intervals));
        RuleNumber = ruleNumber; Target = target; DisplayName = displayName;
        Intervals = Array.AsReadOnly(values);
    }

    public GradeMatchResult Evaluate(ResultItem result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!GradeMetadata.TryRead(result, Target, out var value, out var error))
            return new(RuleNumber, Target, DisplayName, null, GradeMatchStatus.InvalidResult, Array.Empty<GradeInfo>(), error);
        var intervals = Array.AsReadOnly(Intervals.Where(i => value >= i.Min && value < i.Max).ToArray());
        var matches = Array.AsReadOnly(intervals.Select(i => i.Grade).ToArray());
        var status = matches.Count switch { 0 => GradeMatchStatus.NG, 1 => GradeMatchStatus.Matched, _ => GradeMatchStatus.Conflict };
        var message = status switch
        {
            GradeMatchStatus.NG => "未匹配任何档位。",
            GradeMatchStatus.Conflict => $"同时匹配 {matches.Count} 个档位。",
            _ => ""
        };
        return new(RuleNumber, Target, DisplayName, value, status, matches, message) { MatchedIntervals = intervals };
    }
}

/// <summary>每个属性独立分档；不合并为整颗 Chip 的 OK/NG。</summary>
public sealed class GradeEvaluationPlan
{
    public IReadOnlyList<GradeRuleDefinition> Rules { get; }
    public GradeEvaluationPlan(IEnumerable<GradeRuleDefinition> rules) => Rules = Array.AsReadOnly(rules.ToArray());
    public IReadOnlyList<GradeMatchResult> Evaluate(ResultItem result)
        => Array.AsReadOnly(Rules.Select(rule => rule.Evaluate(result)).ToArray());
}
