namespace BarChip.Common.Models;

/// <summary>
/// 表示单个属性的参数分档状态。
/// </summary>
/// <remarks>
/// Matched 表示唯一档位匹配；NG 表示没有匹配档位；Conflict 表示同时匹配多个档位；
/// InvalidResult 表示无法取得有效测量值。上述状态不直接决定整颗 Chip 的合格结论。
/// </remarks>
public enum GradeMatchStatus { Matched, NG, Conflict, InvalidResult }

/// <summary>
/// 保存创建分档计划时的档位信息，避免后续配置修改影响已生成的判定结果。
/// </summary>
/// <param name="Number">档位编号。</param>
/// <param name="Name">档位名称。</param>
/// <param name="Color">档位的显示颜色。</param>
public sealed record GradeInfo(int Number, string Name, string Color);

/// <summary>
/// 表示某一档位的左闭右开数值区间 [Min, Max)。
/// </summary>
/// <param name="Grade">该区间对应的档位信息。</param>
/// <param name="Min">区间下限，包含该边界。</param>
/// <param name="Max">区间上限，不包含该边界。</param>
public sealed record GradeInterval(GradeInfo Grade, double Min, double Max);

/// <summary>
/// 保存单条属性规则的分档结果及全部匹配档位。
/// </summary>
/// <param name="RuleNumber">规则在原配置中的序号，从 1 开始，可能因停用规则而不连续。</param>
/// <param name="Target">被分档属性的路径及可选的光谱点位标识。</param>
/// <param name="DisplayName">创建分档计划时的属性显示名称。</param>
/// <param name="Value">实际参与分档的数值；无法取得有效测量值时为 <see langword="null"/>。</param>
/// <param name="Status">本条规则的分档状态。</param>
/// <param name="Matches">按区间配置顺序保存的匹配档位；Matched 状态要求恰好包含一个档位。</param>
/// <param name="Message">无匹配、冲突或无效结果的原因；唯一匹配时为空字符串。</param>
public sealed record GradeMatchResult(int RuleNumber, GradeMetricTarget Target, string DisplayName,
    double? Value, GradeMatchStatus Status, IReadOnlyList<GradeInfo> Matches, string Message)
{
    /// <summary>获取唯一匹配的档位；状态不是 Matched 时返回 <see langword="null"/>。</summary>
    /// <exception cref="InvalidOperationException">状态为 Matched，但 Matches 不恰好包含一个档位。</exception>
    public GradeInfo? Grade => Status == GradeMatchStatus.Matched ? Matches.Single() : null;
    /// <summary>获取判定时匹配的完整区间集合；冲突时保留所有匹配区间。</summary>
    public IReadOnlyList<GradeInterval> MatchedIntervals { get; init; } = Array.Empty<GradeInterval>();
}

/// <summary>
/// 保存单条属性分档规则的快照，所有档位均使用左闭右开区间 [Min, Max)。
/// </summary>
public sealed class GradeRuleDefinition
{
    /// <summary>获取规则在原配置中的序号。</summary>
    public int RuleNumber { get; }
    /// <summary>获取属性路径及可选的光谱点位标识。</summary>
    public GradeMetricTarget Target { get; }
    /// <summary>获取创建规则时保存的属性显示名称。</summary>
    public string DisplayName { get; }
    /// <summary>获取按配置顺序保存的只读档位区间集合。</summary>
    public IReadOnlyList<GradeInterval> Intervals { get; }

    /// <summary>
    /// 验证并复制档位区间，创建单条属性分档规则。
    /// </summary>
    /// <param name="ruleNumber">规则在原配置中的序号，由调用方提供。</param>
    /// <param name="target">被分档属性的路径及可选的光谱点位标识。</param>
    /// <param name="displayName">用于分档明细的属性显示名称。</param>
    /// <param name="intervals">非空的档位区间序列；档位编号必须唯一，且每个区间满足有限数值 Min &lt; Max。</param>
    /// <remarks>
    /// 允许不同档位的区间重叠；实际值同时落入多个区间时，判定方法返回 Conflict。
    /// 此处不验证目标属性是否存在，也不读取测量值。
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="target"/> 或 <paramref name="intervals"/> 为 <see langword="null"/>。
    /// </exception>
    /// <exception cref="ArgumentException">
    /// 区间序列为空、包含空区间或空档位、档位编号重复，或者区间上下限无效。
    /// </exception>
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

    /// <summary>
    /// 读取目标属性值，并检查其匹配的全部档位区间。
    /// </summary>
    /// <param name="result">包含待分档属性及光谱点结果的测试结果。</param>
    /// <returns>
    /// 唯一匹配时返回 Matched，无匹配时返回 NG，多重匹配时返回 Conflict；
    /// 无法读取有效测量值时返回 InvalidResult，并将 Value 设为 <see langword="null"/>。
    /// </returns>
    /// <remarks>
    /// 各区间包含下限、不包含上限；多重匹配保留全部档位及区间，不自动选择其中一个。
    /// OSA 目标按点位标识匹配。方法不修改测试结果或整颗 Chip 的合格结论。
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="result"/> 为 <see langword="null"/>。</exception>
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

/// <summary>
/// 保存可复用的属性分档规则集合，并为每条规则独立生成分档结果。
/// </summary>
/// <remarks>计划不将各属性的分档结果合并为整颗 Chip 的合格结论。</remarks>
public sealed class GradeEvaluationPlan
{
    /// <summary>获取按执行顺序保存的只读规则集合。</summary>
    public IReadOnlyList<GradeRuleDefinition> Rules { get; }
    /// <summary>
    /// 复制规则序列并创建参数分档计划。
    /// </summary>
    /// <param name="rules">由调用方保证不包含空项的规则序列；允许为空序列。</param>
    /// <exception cref="ArgumentNullException"><paramref name="rules"/> 为 <see langword="null"/>。</exception>
    public GradeEvaluationPlan(IEnumerable<GradeRuleDefinition> rules) => Rules = Array.AsReadOnly(rules.ToArray());
    /// <summary>
    /// 按计划顺序对测试结果执行全部属性分档规则。
    /// </summary>
    /// <param name="result">本次待分档的测试结果。</param>
    /// <returns>按规则顺序排列的只读结果集合；空计划返回空集合。</returns>
    /// <remarks>空计划不读取测试结果；非空计划由各规则验证并读取测试结果。</remarks>
    /// <exception cref="ArgumentNullException">
    /// 执行规则时，<paramref name="result"/> 为 <see langword="null"/>。
    /// </exception>
    public IReadOnlyList<GradeMatchResult> Evaluate(ResultItem result)
        => Array.AsReadOnly(Rules.Select(rule => rule.Evaluate(result)).ToArray());
}
