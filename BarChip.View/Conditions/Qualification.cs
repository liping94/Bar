using System.Collections.ObjectModel;
using System.IO;
using BarChip.Common.Models;
using Newtonsoft.Json;
using Prism.Mvvm;

namespace BarChip.View.Conditions;

/// <summary>
/// 属性可选状态和判断行分别持久化；停用属性不删除判断行或范围。
/// </summary>
public sealed class Qualification
{
    /// <summary>
    /// 已启用的指标键集合。
    /// </summary>
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<string> EnabledMetricKeys { get; set; } = new();
    /// <summary>
    /// 配置规则。
    /// </summary>
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<QualificationRule> Rules { get; set; } = new();
    /// <summary>
    /// 补齐缺省字段并规范化配置结构。
    /// </summary>
    public void Normalize()
    {
        EnabledMetricKeys ??= new(); Rules ??= new();
        if (Rules.Any(r => r is null))
            throw new InvalidDataException(Language.LangService.Instance.GetValue("UiPassCriteriaContainEmptyEntries"));
    }
}

public sealed class QualificationRule : BindableBase
{
    /// <summary>
    /// 获取或设置本行是否参与合格性判定，同时控制本行属性与范围的编辑状态。
    /// </summary>
    public bool IsEnabled { get; set => SetProperty(ref field, value); } = true;
    /// <summary>
    /// 规则作用的目标。
    /// </summary>
    public GradeMetricTarget? Target { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 下限值。
    /// </summary>
    public double? Min { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 上限值。
    /// </summary>
    public double? Max { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 该判断项的自定义标识；留空时默认使用对应指标的默认标识。
    /// </summary>
    public string? Identifier { get; set => SetProperty(ref field, value); }
}
