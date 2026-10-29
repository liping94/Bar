namespace BarChip.View.Conditions;

using System.Collections.ObjectModel;
using System.IO;
using BarChip.Common.Models;
using Newtonsoft.Json;
using Prism.Mvvm;

/// <summary>
/// 只存储业务数据；UI 包装及反射对象不参与序列化。
/// </summary>
public sealed class Classification
{
    public const int GradeCount = 10;
    /// <summary>
    /// 已启用的指标键集合。
    /// </summary>
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<string> EnabledMetricKeys { get; set; } = new();
    /// <summary>
    /// 档位集合。
    /// </summary>
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<ClassificationGrade> Grades { get; set; } = new();
    /// <summary>
    /// 配置规则。
    /// </summary>
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<ClassificationRule> Rules { get; set; } = new();
    /// <summary>
    /// 初始化 Classification 实例。
    /// </summary>
    public Classification() => Normalize();
    /// <summary>
    /// 补齐缺省字段并规范化配置结构。
    /// </summary>
    public void Normalize()
    {
        EnabledMetricKeys ??= new(); Grades ??= new(); Rules ??= new();
        if (Grades.Count > GradeCount || Grades.Any(g => g is null) || Rules.Any(r => r is null))
            throw new InvalidDataException(BarChip.Language.LangService.Instance.GetValue("UiBinningConfigurationHasEmptyEntriesOrMoreThanTen"));
        string[] colors = ["#8B93DC", "#7485CA", "#7698BB", "#69A4AC", "#72AD94", "#96AF80", "#B4AE78", "#C6A074", "#BF8C86", "#A18DAE"];
        while (Grades.Count < GradeCount)
        {
            var index = Grades.Count;
            Grades.Add(new() { Number = index + 1, Name = BarChip.Language.LangService.Instance.Format("UiBin0", index + 1), Color = colors[index] });
        }
        for (var i = 0; i < GradeCount; i++) Grades[i].Number = i + 1;
        foreach (var rule in Rules) rule.Normalize();
    }
}

public sealed class ClassificationGrade : BindableBase
{
    /// <summary>
    /// 数值或序号。
    /// </summary>
    public int Number { get; set; }
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name { get; set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 颜色。
    /// </summary>
    public string Color { get; set => SetProperty(ref field, value); } = "#8B93DC";
}

public sealed class ClassificationRule : BindableBase
{
    /// <summary>
    /// 获取或设置本行是否参与参数分档，同时控制本行属性与范围的编辑状态。
    /// </summary>
    public bool IsEnabled { get; set => SetProperty(ref field, value); } = true;
    /// <summary>
    /// 规则作用的目标。
    /// </summary>
    public GradeMetricTarget? Target { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 范围集合。
    /// </summary>
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<ClassificationRange> Ranges { get; set; } = new();
    /// <summary>
    /// 初始化 ClassificationRule 实例。
    /// </summary>
    public ClassificationRule() => Normalize();
    /// <summary>
    /// 补齐缺省字段并规范化配置结构。
    /// </summary>
    public void Normalize()
    {
        Ranges ??= new();
        if (Ranges.Count > Classification.GradeCount || Ranges.Any(r => r is null))
            throw new InvalidDataException(BarChip.Language.LangService.Instance.GetValue("UiCriteriaContainEmptyRangesOrMoreThanTenBins"));
        while (Ranges.Count < Classification.GradeCount) Ranges.Add(new());
    }
}

public sealed class ClassificationRange : BindableBase
{
    /// <summary>
    /// 下限值。
    /// </summary>
    public double? Min { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 上限值。
    /// </summary>
    public double? Max { get; set => SetProperty(ref field, value); }
}
