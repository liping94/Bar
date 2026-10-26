namespace BarChip.Common.Models;

/// <summary>
/// 指定合格性判定属性的来源分组。
/// </summary>
/// <remarks>Liv 表示 ResultItem 的外部属性；Osa 表示指定 OsaPoint 的内部属性。</remarks>
public enum QualificationGroup { Liv, Osa }

/// <summary>
/// 表示单条合格规则或合格性汇总结果的状态。
/// </summary>
/// <remarks>
/// Passed 表示满足条件；Failed 表示测量值超出范围；InvalidResult 表示无法取得有效测量值；
/// NotConfigured 仅用于没有判定规则的汇总结果，不表示合格。
/// </remarks>
public enum QualificationStatus { Passed, Failed, InvalidResult, NotConfigured }

/// <summary>
/// 保存单条合格规则在判定时的属性值、范围和判定状态。
/// </summary>
/// <param name="RuleNumber">规则在原配置中的序号，从 1 开始，可能因停用规则而不连续。</param>
/// <param name="Group">属性所属的 LIV 或 OSA 分组。</param>
/// <param name="Target">被判定属性的路径及可选的光谱点位标识。</param>
/// <param name="DisplayName">判定计划创建时的属性显示名称。</param>
/// <param name="Min">合格范围下限，包含该边界。</param>
/// <param name="Max">合格范围上限，包含该边界。</param>
/// <param name="Value">实际参与判定的数值；无法取得有效测量值时为 <see langword="null"/>。</param>
/// <param name="Status">本条规则的判定状态。</param>
/// <param name="Message">失败或无效结果的原因；判定通过时为空字符串。</param>
public sealed record QualificationMatchResult(int RuleNumber, QualificationGroup Group,
    GradeMetricTarget Target, string DisplayName, double Min, double Max,
    double? Value, QualificationStatus Status, string Message);

/// <summary>
/// 汇总一次合格性判定的逐条明细及总体状态。
/// </summary>
/// <remarks>
/// 无规则时为 NotConfigured；有规则时优先报告 InvalidResult，其次为 Failed，仅全部通过时为 Passed。
/// 汇总过程保留全部明细，不因某条规则失败而提前终止。
/// </remarks>
public sealed class QualificationEvaluationResult
{
    /// <summary>获取按计划规则顺序排列的只读判定明细。</summary>
    public IReadOnlyList<QualificationMatchResult> Items { get; }
    /// <summary>获取本次判定的总体状态。</summary>
    public QualificationStatus Status { get; }
    /// <summary>获取是否存在判定规则且所有规则均通过。</summary>
    public bool IsQualified => Status == QualificationStatus.Passed;
    /// <summary>获取可用于合并 Chip 结论的三态合格结果。</summary>
    /// <value>
    /// 未配置规则时为 <see langword="null"/>；全部规则通过时为 <see langword="true"/>；
    /// 存在越界或无效测量值时为 <see langword="false"/>。
    /// </value>
    public bool? Passed => Status == QualificationStatus.NotConfigured ? null : IsQualified;
    /// <summary>
    /// 复制逐条判定明细并计算总体状态。
    /// </summary>
    /// <param name="items">由规则判定生成的非空引用明细序列；允许为空序列。</param>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> 为 <see langword="null"/>。</exception>
    internal QualificationEvaluationResult(IEnumerable<QualificationMatchResult> items)
    {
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
    /// <summary>获取规则在原配置中的序号。</summary>
    public int RuleNumber { get; }
    /// <summary>获取属性所属的判定分组。</summary>
    public QualificationGroup Group { get; }
    /// <summary>获取属性路径及可选的光谱点位标识。</summary>
    public GradeMetricTarget Target { get; }
    /// <summary>获取创建规则时保存的属性显示名称。</summary>
    public string DisplayName { get; }
    /// <summary>获取合格范围下限，包含该边界。</summary>
    public double Min { get; }
    /// <summary>获取合格范围上限，包含该边界。</summary>
    public double Max { get; }
    /// <summary>
    /// 验证规则的分组、目标结构和范围，并创建合格条件快照。
    /// </summary>
    /// <param name="ruleNumber">规则序号，必须大于或等于 1。</param>
    /// <param name="group">属性来源分组。</param>
    /// <param name="target">属性路径；OSA 目标还需指定 OsaPoints 集合及非空点位标识。</param>
    /// <param name="displayName">用于判定明细的属性显示名称。</param>
    /// <param name="min">有限数值下限，不得大于 <paramref name="max"/>。</param>
    /// <param name="max">有限数值上限；允许与 <paramref name="min"/> 相等。</param>
    /// <remarks>
    /// 此处仅验证目标结构与分组是否匹配，不验证目标属性是否存在，也不读取测量值。
    /// 属性或点位无法解析时，由执行判定的方法返回 InvalidResult。
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> 为 <see langword="null"/>。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="ruleNumber"/> 小于 1。</exception>
    /// <exception cref="ArgumentException">
    /// 上下限不是有限数值、下限大于上限，或者分组与目标结构不匹配。
    /// </exception>
    public QualificationRuleDefinition(int ruleNumber, QualificationGroup group, GradeMetricTarget target,
        string displayName, double min, double max)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (ruleNumber < 1) throw new ArgumentOutOfRangeException(nameof(ruleNumber));
        if (!double.IsFinite(min) || !double.IsFinite(max) || min > max)
            throw new ArgumentException("合格范围必须为有限数值，并满足 Min ≤ Max。");
        var validGroup = group switch
        {
            QualificationGroup.Liv => target.CollectionPath is null && target.PointId is null,
            QualificationGroup.Osa => target.CollectionPath == nameof(ResultItem.OsaPoints)
                && target.PointId is { } id && id != Guid.Empty,
            _ => false
        };
        if (!validGroup) throw new ArgumentException("LIV 只能使用外部属性，OSA 只能使用具有有效点位身份的 OsaPoint 属性。", nameof(target));
        RuleNumber = ruleNumber; Group = group; Target = target; DisplayName = displayName; Min = min; Max = max;
    }
    /// <summary>
    /// 读取目标属性值，并按包含上下限的闭区间判断其合格性。
    /// </summary>
    /// <param name="result">包含待判定属性及光谱点结果的测试结果。</param>
    /// <returns>
    /// 包含实际数值、规则范围和状态的明细；无法读取有效值时，Value 为
    /// <see langword="null"/>，状态为 <see cref="QualificationStatus.InvalidResult"/>，Message 说明原因。
    /// </returns>
    /// <remarks>
    /// OSA 目标按点位标识匹配，点位缺失或重复均视为无效结果。方法不修改输入对象。
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="result"/> 为 <see langword="null"/>。</exception>
    public QualificationMatchResult Evaluate(ResultItem result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!GradeMetadata.TryRead(result, Target, out var value, out var error))
            return new(RuleNumber, Group, Target, DisplayName, Min, Max, null, QualificationStatus.InvalidResult, error);
        var passed = value >= Min && value <= Max;
        return new(RuleNumber, Group, Target, DisplayName, Min, Max, value,
            passed ? QualificationStatus.Passed : QualificationStatus.Failed, passed ? "" : "测试值超出合格范围。");
    }
}

/// <summary>
/// 保存供重复使用的合格规则快照，并汇总各规则对测试结果的判定。
/// </summary>
/// <remarks>通常在测试开始前创建；所有规则均通过才判定合格，空计划不产生合格结论。</remarks>
public sealed class QualificationEvaluationPlan
{
    /// <summary>获取按执行顺序保存的只读规则集合。</summary>
    public IReadOnlyList<QualificationRuleDefinition> Rules { get; }
    /// <summary>
    /// 复制规则序列并创建可复用的合格性判定计划。
    /// </summary>
    /// <param name="rules">已构造的规则序列；允许为空序列，不允许包含空项。</param>
    /// <exception cref="ArgumentNullException"><paramref name="rules"/> 为 <see langword="null"/>。</exception>
    /// <exception cref="ArgumentException"><paramref name="rules"/> 包含空项。</exception>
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
    /// <remarks>方法不修改输入对象，也不将汇总结果写入运行数据。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="result"/> 为 <see langword="null"/>。</exception>
    public QualificationEvaluationResult Evaluate(ResultItem result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return new(Rules.Select(rule => rule.Evaluate(result)));
    }
}
