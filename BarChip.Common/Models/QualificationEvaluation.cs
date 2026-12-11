namespace BarChip.Common.Models;

using Newtonsoft.Json;

/// <summary>
/// 表示单条合格规则或合格性汇总结果的状态。
/// </summary>
public enum QualificationStatus { Passed, Failed, InvalidResult, NotConfigured }

/// <summary>
/// 保存单条合格规则在判定时的属性值、范围和判定状态。
/// </summary>
/// <param name="RuleNumber">规则序号。</param>
/// <param name="Target">规则作用的目标。</param>
/// <param name="DisplayName">显示名称。</param>
/// <param name="Identifier">判断项标识。</param>
/// <param name="Min">下限值。</param>
/// <param name="Max">上限值。</param>
/// <param name="Value">当前值。</param>
/// <param name="Status">状态说明。</param>
/// <param name="Message">提示或日志消息。</param>
public sealed record QualificationMatchResult(int RuleNumber,
    GradeMetricTarget Target, string DisplayName, string Identifier, double Min, double Max,
    double? Value, QualificationStatus Status, string Message);

/// <summary>
/// 汇总一次合格性判定的逐条明细及总体状态。
/// </summary>
public sealed class QualificationEvaluationResult
{
    /// <summary>
    /// 获取按计划规则顺序排列的只读判定明细。
    /// </summary>
    public IReadOnlyList<QualificationMatchResult> Items { get; }
    /// <summary>
    /// 获取本次判定的总体状态。
    /// </summary>
    public QualificationStatus Status { get; }
    /// <summary>
    /// 获取是否存在判定规则且所有规则均通过。
    /// </summary>
    public bool IsQualified => Status == QualificationStatus.Passed;
    /// <summary>
    /// 获取可用于合并 Chip 结论的三态合格结果。
    /// </summary>
    public bool? Passed => Status == QualificationStatus.NotConfigured ? null : IsQualified;
    /// <summary>
    /// 复制逐条判定明细并计算总体状态。
    /// </summary>
    /// <param name="items">由规则判定生成的非空引用明细序列；允许为空序列。</param>
    [JsonConstructor]
    internal QualificationEvaluationResult(IEnumerable<QualificationMatchResult> items)
    {
        // 历史恢复同样从逐条明细计算总体状态，避免持久化的两个结论不一致。
        ArgumentNullException.ThrowIfNull(items);
        Items = Array.AsReadOnly(items.ToArray());
        Status = Items.Count == 0 ? QualificationStatus.NotConfigured
            : Items.Any(i => i.Status == QualificationStatus.InvalidResult) ? QualificationStatus.InvalidResult
            : Items.Any(i => i.Status == QualificationStatus.Failed) ? QualificationStatus.Failed
            : QualificationStatus.Passed;
    }
}

/// <summary>
/// 表示一条使用闭区间 [Min, Max] 的合格条件快照。
/// </summary>
public sealed class QualificationRuleDefinition
{
    /// <summary>
    /// 获取规则在原配置中的序号。
    /// </summary>
    public int RuleNumber { get; }
    /// <summary>
    /// 获取稳定指标身份及可选的测量点位标识。
    /// </summary>
    public GradeMetricTarget Target { get; }
    /// <summary>
    /// 获取创建规则时保存的属性显示名称。
    /// </summary>
    public string DisplayName { get; }
    /// <summary>
    /// 获取该规则的标识；未自定义时回退到指标默认标识。
    /// </summary>
    public string Identifier { get; }
    /// <summary>
    /// 获取合格范围下限，包含该边界。
    /// </summary>
    public double Min { get; }
    /// <summary>
    /// 获取合格范围上限，包含该边界。
    /// </summary>
    public double Max { get; }
    /// <summary>
    /// 验证规则的分组、目标结构和范围，并创建合格条件快照。
    /// </summary>
    /// <param name="ruleNumber">规则序号，必须大于或等于 1。</param>
    /// <param name="target">稳定的集合、配置点及指标身份。</param>
    /// <param name="displayName">用于判定明细的属性显示名称。</param>
    /// <param name="min">有限数值下限，不得大于 <paramref name="max" />。</param>
    /// <param name="max">有限数值上限；允许与 <paramref name="min" /> 相等。</param>
    /// <param name="identifier">可选的自定义条件标识；空白时自动回退到指标默认标识。</param>
    public QualificationRuleDefinition(int ruleNumber, GradeMetricTarget target,
        string displayName, double min, double max, string? identifier = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (ruleNumber < 1) throw new ArgumentOutOfRangeException(nameof(ruleNumber));
        if (!double.IsFinite(min) || !double.IsFinite(max) || min > max)
            throw new ArgumentException("合格范围必须为有限数值，并满足 Min ≤ Max。");
        var field = ResultMetadata.ResolveRuleField(target);
        RuleNumber = ruleNumber;
        Target = target;
        DisplayName = displayName;
        Identifier = string.IsNullOrWhiteSpace(identifier) ? field.DefaultHeader : identifier.Trim();
        Min = min;
        Max = max;
    }
    /// <summary>
    /// 读取目标属性值，并按包含上下限的闭区间判断其合格性。
    /// </summary>
    /// <param name="result">包含待判定属性及测量点结果的测试结果。</param>
    /// <returns>包含实际数值、规则范围和状态的明细；无法读取有效值时，Value 为 <see langword="null" />，状态为 <see cref="QualificationStatus.InvalidResult" />，Message 说明原因。</returns>
    public QualificationMatchResult Evaluate(ResultItem result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!ResultMetadata.TryRead(result, Target, out var value, out var error))
            return new(RuleNumber, Target, DisplayName, Identifier, Min, Max, null, QualificationStatus.InvalidResult, error);
        var passed = value >= Min && value <= Max;
        return new(RuleNumber, Target, DisplayName, Identifier, Min, Max, value,
            passed ? QualificationStatus.Passed : QualificationStatus.Failed, passed ? "" : "测试值超出合格范围。");
    }
}

/// <summary>
/// 保存供重复使用的合格规则快照，并汇总各规则对测试结果的判定。
/// </summary>
public sealed class QualificationEvaluationPlan
{
    /// <summary>
    /// 获取按执行顺序保存的只读规则集合。
    /// </summary>
    public IReadOnlyList<QualificationRuleDefinition> Rules { get; }
    /// <summary>
    /// 复制规则序列并创建可复用的合格性判定计划。
    /// </summary>
    /// <param name="rules">已构造的规则序列；允许为空序列，不允许包含空项。</param>
    public QualificationEvaluationPlan(IEnumerable<QualificationRuleDefinition> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var values = rules.ToArray();
        if (values.Any(r => r is null)) throw new ArgumentException("合格判断项不能为 null。", nameof(rules));
        Rules = Array.AsReadOnly(values);
    }
    /// <summary>
    /// 按计划顺序执行所有合格规则并汇总判定状态。
    /// </summary>
    /// <param name="result">本次待判定的测试结果。</param>
    /// <returns>保留全部规则明细的汇总结果；空计划返回 NotConfigured 状态。</returns>
    public QualificationEvaluationResult Evaluate(ResultItem result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return new(Rules.Select(rule => rule.Evaluate(result)));
    }
}
