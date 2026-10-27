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
    public static IReadOnlyList<GradeMetricDefinition> Metrics(StationCondition station)
        => ClassificationService.Metrics(station).Where(m => m.Target.CollectionPath is null
            || m.Target.CollectionPath == nameof(ResultItem.OsaPoints)).ToArray();
    /// <summary>
    /// 检查属性目标的结构是否符合指定的合格性判定分组。
    /// </summary>
    /// <param name="target">待检查的非空属性目标。</param>
    /// <param name="group">目标应归属的 LIV 或 OSA 分组。</param>
    /// <returns>目标结构符合分组要求时为 <see langword="true" />；否则为 <see langword="false" />。</returns>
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
    public static QualificationEvaluationResult Evaluate(StationCondition station, ResultItem result)
        => result.EvaluateQualification(CreatePlan(station));
}
