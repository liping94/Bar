using System.Collections.ObjectModel;
using System.IO;
using BarChip.Common.Models;
using Newtonsoft.Json;
using Prism.Mvvm;

namespace BarChip.View.Conditions;

/// <summary>属性可选状态和判断行分别持久化；停用属性不删除判断行或范围。</summary>
public sealed class Qualification
{
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<string> EnabledMetricKeys { get; set; } = new();
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<QualificationRule> Rules { get; set; } = new();
    public void Normalize()
    {
        EnabledMetricKeys ??= new(); Rules ??= new();
        if (Rules.Any(r => r is null || !Enum.IsDefined(typeof(QualificationGroup), r.Group)))
            throw new InvalidDataException("合格条件包含空判断项或无效分组。");
    }
}

public sealed class QualificationRule : BindableBase
{
    public QualificationGroup Group { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 获取或设置本行是否参与合格性判定，同时控制本行属性与范围的编辑状态。
    /// </summary>
    /// <remarks>
    /// 为 false 时保留目标及范围，跳过本行的属性、范围校验，不将本行加入判定计划。
    /// 此状态与左侧属性是否可选相互独立。
    /// </remarks>
    public bool IsEnabled { get; set => SetProperty(ref field, value); } = true;
    public GradeMetricTarget? Target { get; set => SetProperty(ref field, value); }
    public double? Min { get; set => SetProperty(ref field, value); }
    public double? Max { get; set => SetProperty(ref field, value); }
}
