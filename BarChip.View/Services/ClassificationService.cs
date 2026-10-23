using System.Text.RegularExpressions;
using BarChip.Common.Models;
using BarChip.View.Conditions;

namespace BarChip.View.Services;

public sealed record GradeMetricDefinition(GradeMetricTarget Target, string PropertyName, string DisplayName,
    string SelectionLabel, string PropertyPath, string GroupKey, string GroupLabel, string? PointKey, string? PointLabel)
{
    public string Key => GradeMetadata.Key(Target);
}

/// <summary>将类型元数据和当前工位的光谱配置组合，不依赖测试结果实例。</summary>
public static class ClassificationService
{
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

    /// <summary>测试开始前冻结配置；每个启用属性独立返回匹配档位或 NG / 冲突。</summary>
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

    public static IReadOnlyList<GradeMatchResult> Evaluate(StationCondition station, ResultItem result)
        => CreatePlan(station).Evaluate(result);
}
