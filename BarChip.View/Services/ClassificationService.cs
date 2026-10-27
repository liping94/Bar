using System.Text.RegularExpressions;
using BarChip.Common.Models;
using BarChip.View.Conditions;

namespace BarChip.View.Services;

/// <summary>
/// 判定规则可使用的指标及其配置来源。
/// </summary>
/// <param name="Target">规则作用的目标。</param>
/// <param name="PropertyName">属性元数据名称。</param>
/// <param name="DisplayName">显示名称。</param>
/// <param name="SelectionLabel">当前选择标签。</param>
/// <param name="PropertyPath">属性元数据路径。</param>
/// <param name="GroupKey">分组键。</param>
/// <param name="GroupLabel">分组标签。</param>
/// <param name="PointKey">测量点键。</param>
/// <param name="PointLabel">测量点标签。</param>
public sealed record GradeMetricDefinition(GradeMetricTarget Target, string PropertyName, string DisplayName,
    string SelectionLabel, string PropertyPath, string GroupKey, string GroupLabel, string? PointKey, string? PointLabel)
{
    /// <summary>
    /// 用于查找或绑定的键。
    /// </summary>
    public string Key => GradeMetadata.Key(Target);
}

/// <summary>
/// 将类型元数据和当前工位的光谱配置组合，不依赖测试结果实例。
/// </summary>
public static class ClassificationService
{
    /// <summary>
    /// 根据 ResultItem 的 Grade 元数据及当前工位光谱点配置生成可选属性定义。
    /// </summary>
    /// <param name="station">提供光谱点配置的非空工位对象。</param>
    /// <returns>全部外部属性及按配置点展开的集合属性，不按属性启用状态筛选。</returns>
    public static IReadOnlyList<GradeMetricDefinition> Metrics(StationCondition station)
    {
        station.SpectralCondition?.NormalizePointIds();
        var result = new List<GradeMetricDefinition>();
        foreach (var member in GradeMetadata.Describe(typeof(ResultItem)))
        {
            if (member.CollectionPath is null)
            {
                result.Add(new(new(member.MemberPath), member.MemberPath, member.DisplayName, member.DisplayName,
                    member.MemberPath, "scalar", "单值属性", null, null));
                continue;
            }
            // 集合来源集中注册于此；Common 模型不依赖 View 层工位配置。
            if (member.CollectionPath != nameof(ResultItem.OsaPoints))
                throw new InvalidOperationException($"尚未为集合 {member.CollectionPath} 注册配置点来源。");
            var points = station.SpectralCondition?.ConditionItems;
            if (points is null) continue;
            for (var i = 0; i < points.Count; i++)
            {
                var point = points[i];
                var name = string.IsNullOrWhiteSpace(point.Name) ? $"光谱点 {i + 1}" : point.Name;
                result.Add(new(new(member.MemberPath, member.CollectionPath, point.PointId), member.MemberPath,
                    member.DisplayName, $"{name} [{i}] · {member.DisplayName}", $"{member.CollectionPath}[{i}].{member.MemberPath}",
                    member.CollectionPath, member.CollectionDisplayName ?? member.CollectionPath,
                    $"{member.CollectionPath}/{point.PointId:D}", $"{name} [{i}]"));
            }
        }
        return result;
    }

    /// <summary>
    /// 验证工位档位信息以及启用规则的属性可用性和数值范围。
    /// </summary>
    /// <param name="station">包含分档条件和光谱点配置的非空工位对象。</param>
    /// <returns>先按档位、再按规则和区间顺序排列的错误消息；验证通过时返回空集合。</returns>
    public static IReadOnlyList<string> Validate(StationCondition station)
    {
        var settings = station.Classification ??= new();
        settings.Normalize();
        var available = Metrics(station).Where(m => settings.EnabledMetricKeys.Contains(m.Key)).Select(m => m.Target).ToHashSet();
        var errors = new List<string>();
        for (var i = 0; i < settings.Grades.Count; i++)
        {
            var grade = settings.Grades[i];
            if (string.IsNullOrWhiteSpace(grade.Name)) errors.Add($"第 {i + 1} 档：请填写档位名称。");
            if (grade.Color is null || !Regex.IsMatch(grade.Color, "^#(?:[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$"))
                errors.Add($"第 {i + 1} 档：颜色无效。");
        }
        for (var i = 0; i < settings.Rules.Count; i++)
        {
            var rule = settings.Rules[i];
            if (!rule.IsEnabled) continue;
            if (rule.Target is null || !available.Contains(rule.Target))
            {
                errors.Add($"第 {i + 1} 行：请选择已启用且点位存在的判断项。");
                continue;
            }
            for (var g = 0; g < rule.Ranges.Count; g++)
            {
                var range = rule.Ranges[g];
                if (range.Min is not double min || range.Max is not double max || !double.IsFinite(min)
                    || !double.IsFinite(max) || min >= max)
                    errors.Add($"第 {i + 1} 行 · 第 {g + 1} 档：范围为 [Min, Max)，请填写有限数值，且 Min < Max。");
            }
        }
        return errors;
    }

    /// <summary>
    /// 验证工位分档配置，并将启用规则转换为可复用的参数分档计划。
    /// </summary>
    /// <param name="station">提供属性、档位信息及区间配置的非空工位对象。</param>
    /// <returns>保存启用规则、档位信息和区间快照的计划；没有启用规则时返回空计划。</returns>
    public static GradeEvaluationPlan CreatePlan(StationCondition station)
    {
        var errors = Validate(station);
        if (errors.Count != 0) throw new InvalidOperationException(errors[0]);
        var metrics = Metrics(station).ToDictionary(m => m.Target);
        var settings = station.Classification;
        return new(settings.Rules.Select((rule, index) => (rule, index)).Where(item => item.rule.IsEnabled)
            .Select(item => new GradeRuleDefinition(item.index + 1, item.rule.Target!, metrics[item.rule.Target!].SelectionLabel,
                item.rule.Ranges.Select((range, gradeIndex) =>
                {
                    var grade = settings.Grades[gradeIndex];
                    return new GradeInterval(new(grade.Number, grade.Name, grade.Color), range.Min!.Value, range.Max!.Value);
                }))));
    }

    /// <summary>
    /// 根据当前工位配置创建计划，并对测试结果执行参数分档。
    /// </summary>
    /// <param name="station">提供当前分档条件的非空工位对象。</param>
    /// <param name="result">待分档的测试结果。</param>
    /// <returns>按启用规则顺序排列的只读分档结果集合；无启用规则时返回空集合。</returns>
    public static IReadOnlyList<GradeMatchResult> Evaluate(StationCondition station, ResultItem result)
        => result.EvaluateGrades(CreatePlan(station));
}
