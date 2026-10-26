using BarChip.Common.Models;
using BarChip.View.Conditions;

namespace BarChip.View.Services;

/// <summary>
/// 将工位合格条件转换为针对 ResultItem 的判定计划，并提供属性发现与配置验证能力。
/// </summary>
public static class QualificationService
{
    /// <summary>
    /// 获取当前工位可用于合格性判定的外部属性及各光谱点的内部属性。
    /// </summary>
    /// <param name="station">提供光谱点配置的非空工位对象。</param>
    /// <returns>包含 LIV 外部属性和 OsaPoints 内部属性的定义集合，尚未按属性启用状态筛选。</returns>
    /// <remarks>
    /// 属性来源于 Grade 元数据；光谱点按配置逐一展开，并使用稳定的点位标识。
    /// 调用期间可能初始化光谱点集合，或为缺少标识的配置点生成标识。
    /// </remarks>
    /// <exception cref="System.IO.InvalidDataException">光谱配置包含空点位或重复点位标识。</exception>
    /// <exception cref="InvalidOperationException">属性元数据无效，或集合属性尚未注册配置点来源。</exception>
    public static IReadOnlyList<GradeMetricDefinition> Metrics(StationCondition station)
        => ClassificationService.Metrics(station).Where(m => m.Target.CollectionPath is null
            || m.Target.CollectionPath == nameof(ResultItem.OsaPoints)).ToArray();
    /// <summary>
    /// 检查属性目标的结构是否符合指定的合格性判定分组。
    /// </summary>
    /// <param name="target">待检查的非空属性目标。</param>
    /// <param name="group">目标应归属的 LIV 或 OSA 分组。</param>
    /// <returns>目标结构符合分组要求时为 <see langword="true"/>；否则为 <see langword="false"/>。</returns>
    /// <remarks>
    /// LIV 要求无集合路径且无点位标识；OSA 要求集合路径为 OsaPoints 且点位标识非空。
    /// 本方法不验证属性或点位是否实际存在，也不检查属性启用状态。
    /// </remarks>
    public static bool BelongsTo(GradeMetricTarget target, QualificationGroup group) => group switch
    {
        QualificationGroup.Liv => target.CollectionPath is null && target.PointId is null,
        QualificationGroup.Osa => target.CollectionPath == nameof(ResultItem.OsaPoints) && target.PointId is { } id && id != Guid.Empty,
        _ => false
    };
    /// <summary>
    /// 验证当前工位中启用的合格规则是否具有可用属性及有效范围。
    /// </summary>
    /// <param name="station">包含合格条件和光谱点配置的非空工位对象。</param>
    /// <returns>按规则配置顺序排列的错误消息；验证通过时返回空集合。</returns>
    /// <remarks>
    /// 初始化缺失的合格配置并执行规范化；属性发现还可能补充光谱点标识。
    /// 停用规则不参与业务校验。启用规则必须选择本组已启用且仍存在的属性，并满足有限数值 Min ≤ Max。
    /// 配置结构或元数据错误通过异常报告，不转换为返回集合中的错误消息。
    /// </remarks>
    /// <exception cref="System.IO.InvalidDataException">规则、分组或光谱点配置的结构无效。</exception>
    /// <exception cref="InvalidOperationException">属性元数据无效，或集合属性尚未注册配置点来源。</exception>
    public static IReadOnlyList<string> Validate(StationCondition station)
    {
        var settings = station.Qualification ??= new(); settings.Normalize();
        var available = Metrics(station).Where(m => settings.EnabledMetricKeys.Contains(m.Key)).Select(m => m.Target).ToHashSet();
        var errors = new List<string>();
        for (var i = 0; i < settings.Rules.Count; i++)
        {
            var rule = settings.Rules[i]; if (!rule.IsEnabled) continue;
            var prefix = $"第 {i + 1} 行（{rule.Group.ToString().ToUpperInvariant()}）";
            if (rule.Target is null || !available.Contains(rule.Target) || !BelongsTo(rule.Target, rule.Group))
                errors.Add($"{prefix}：请选择本组已启用且点位存在的判断属性。");
            else if (rule.Min is not double min || rule.Max is not double max || !double.IsFinite(min) || !double.IsFinite(max) || min > max)
                errors.Add($"{prefix}：请填写有限数值，且 Min ≤ Max；两端均包含。");
        }
        return errors;
    }
    /// <summary>
    /// 验证工位合格条件，并将启用规则转换为可复用的合格性判定计划。
    /// </summary>
    /// <param name="station">提供合格规则及属性显示信息的非空工位对象。</param>
    /// <returns>保存启用规则快照的判定计划；没有启用规则时返回空计划。</returns>
    /// <remarks>
    /// 创建过程可能规范化配置。计划保存创建时的目标、名称和范围，后续修改配置不改变已创建的计划。
    /// 规则编号沿用原配置中的索引加 1，停用规则被跳过后编号可能不连续。
    /// </remarks>
    /// <exception cref="InvalidOperationException">配置验证失败，或属性元数据及集合来源无效。</exception>
    /// <exception cref="System.IO.InvalidDataException">规则、分组或光谱点配置的结构无效。</exception>
    public static QualificationEvaluationPlan CreatePlan(StationCondition station)
    {
        var errors = Validate(station);
        if (errors.Count > 0) throw new InvalidOperationException(errors[0]);
        var metrics = Metrics(station).ToDictionary(m => m.Target);
        return new(station.Qualification.Rules.Select((rule, index) => (rule, index)).Where(p => p.rule.IsEnabled)
            .Select(p => new QualificationRuleDefinition(p.index + 1, p.rule.Group, p.rule.Target!,
                metrics[p.rule.Target!].SelectionLabel, p.rule.Min!.Value, p.rule.Max!.Value)));
    }
    /// <summary>
    /// 根据当前工位配置创建计划，并对测试结果执行合格性判定。
    /// </summary>
    /// <param name="station">提供当前合格条件的非空工位对象。</param>
    /// <param name="result">待判定的测试结果。</param>
    /// <returns>包含全部规则明细和总体状态的合格性判定结果。</returns>
    /// <remarks>
    /// 每次调用重新创建计划，并可能规范化配置；不修改测试结果或运行数据中的 Chip 结论。
    /// 批量判定且要求规则一致时，应复用 CreatePlan 返回的计划。
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="result"/> 为 <see langword="null"/>。</exception>
    /// <exception cref="InvalidOperationException">配置验证失败，或属性元数据及集合来源无效。</exception>
    /// <exception cref="System.IO.InvalidDataException">规则、分组或光谱点配置的结构无效。</exception>
    public static QualificationEvaluationResult Evaluate(StationCondition station, ResultItem result)
        => result.EvaluateQualification(CreatePlan(station));
}
