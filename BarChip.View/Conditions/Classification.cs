namespace BarChip.View.Conditions;

using System.Collections.ObjectModel;
using System.IO;
using BarChip.Common.Models;
using Newtonsoft.Json;
using Prism.Mvvm;

/// <summary>只存储业务数据；UI 包装及反射对象不参与序列化。</summary>
public sealed class Classification
{
    public const int GradeCount = 10;
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<string> EnabledMetricKeys { get; set; } = new();
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<ClassificationGrade> Grades { get; set; } = new();
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<ClassificationRule> Rules { get; set; } = new();
    public Classification() => Normalize();
    public void Normalize()
    {
        EnabledMetricKeys ??= new(); Grades ??= new(); Rules ??= new();
        if (Grades.Count > GradeCount || Grades.Any(g => g is null) || Rules.Any(r => r is null))
            throw new InvalidDataException("分档配置包含空项或超过十个档位。");
        string[] colors = ["#8B93DC", "#7485CA", "#7698BB", "#69A4AC", "#72AD94", "#96AF80", "#B4AE78", "#C6A074", "#BF8C86", "#A18DAE"];
        while (Grades.Count < GradeCount)
        {
            var index = Grades.Count;
            Grades.Add(new() { Number = index + 1, Name = $"档位{index + 1}", Color = colors[index] });
        }
        for (var i = 0; i < GradeCount; i++) Grades[i].Number = i + 1;
        foreach (var rule in Rules) rule.Normalize();
    }
}

public sealed class ClassificationGrade : BindableBase
{
    public int Number { get; set; }
    public string Name { get; set => SetProperty(ref field, value); } = "";
    public string Color { get; set => SetProperty(ref field, value); } = "#8B93DC";
}

public sealed class ClassificationRule : BindableBase
{
    /// <summary>
    /// 获取或设置本行是否参与参数分档，同时控制本行属性与范围的编辑状态。
    /// </summary>
    /// <remarks>
    /// 为 false 时保留目标及各档范围，跳过本行的属性、范围校验，不将本行加入分档计划。
    /// 此状态与左侧属性是否可选相互独立。
    /// </remarks>
    public bool IsEnabled { get; set => SetProperty(ref field, value); } = true;
    public GradeMetricTarget? Target { get; set => SetProperty(ref field, value); }
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<ClassificationRange> Ranges { get; set; } = new();
    public ClassificationRule() => Normalize();
    public void Normalize()
    {
        Ranges ??= new();
        if (Ranges.Count > Classification.GradeCount || Ranges.Any(r => r is null))
            throw new InvalidDataException("判断项包含空范围或超过十档。");
        while (Ranges.Count < Classification.GradeCount) Ranges.Add(new());
    }
}

public sealed class ClassificationRange : BindableBase
{
    public double? Min { get; set => SetProperty(ref field, value); }
    public double? Max { get; set => SetProperty(ref field, value); }
}
