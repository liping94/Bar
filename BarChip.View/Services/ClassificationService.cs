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
    /// <summary>
    /// 根据 ResultItem 的 Grade 元数据及当前工位光谱点配置生成可选属性定义。
    /// </summary>
    /// <param name="station">提供光谱点配置的非空工位对象。</param>
    /// <returns>全部外部属性及按配置点展开的集合属性，不按属性启用状态筛选。</returns>
    /// <remarks>
    /// 调用期间规范化光谱点标识，可能初始化点位集合或为缺少标识的配置点生成标识。
    /// 集合属性通过稳定的点位标识定位；显示名称中的索引仅用于展示。
    /// </remarks>
    /// <exception cref="System.IO.InvalidDataException">光谱配置包含空点位或重复点位标识。</exception>
    /// <exception cref="InvalidOperationException">属性元数据无效，或集合属性尚未注册配置点来源。</exception>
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
    /// <remarks>
    /// 初始化缺失配置、补足十档信息和规则区间，并规范化光谱点标识。
    /// 停用规则不参与业务校验；启用规则的各区间必须满足有限数值 Min &lt; Max。
    /// 区间重叠不在此处作为错误报告，实际多重匹配由判定结果标记为 Conflict。
    /// 配置结构或元数据错误直接抛出异常。
    /// </remarks>
    /// <exception cref="System.IO.InvalidDataException">配置包含空项、超过十档，或光谱点标识重复。</exception>
    /// <exception cref="InvalidOperationException">属性元数据无效，或集合属性尚未注册配置点来源。</exception>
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
    /// <remarks>
    /// 创建过程可能规范化配置。后续修改配置不会改变计划中已保存的属性名称、档位信息和范围。
    /// 规则编号保留原配置索引加 1；各属性独立分档，不合并为 Chip 的合格结论。
    /// </remarks>
    /// <exception cref="InvalidOperationException">配置验证失败，或属性元数据及集合来源无效。</exception>
    /// <exception cref="System.IO.InvalidDataException">配置包含空项、超过十档，或光谱点标识重复。</exception>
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
    /// <remarks>
    /// 每次调用重新创建计划，并可能规范化配置；不修改测试结果或运行数据中的 Chip 结论。
    /// 批量分档且要求规则一致时，应复用 CreatePlan 返回的计划。
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="result"/> 为 <see langword="null"/>。</exception>
    /// <exception cref="InvalidOperationException">配置验证失败，或属性元数据及集合来源无效。</exception>
    /// <exception cref="System.IO.InvalidDataException">配置包含空项、超过十档，或光谱点标识重复。</exception>
    public static IReadOnlyList<GradeMatchResult> Evaluate(StationCondition station, ResultItem result)
        => result.EvaluateGrades(CreatePlan(station));
}
