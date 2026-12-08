using System.Collections;
using System.Collections.ObjectModel;
using System.Reflection;
using BarChip.Common.Models.Conditions;
using Newtonsoft.Json;

namespace BarChip.Common.Models;

/// <summary>
/// 编辑与运行共用的测试配置。普通属性只在这里或其子模型定义一次，启动时自动深拷贝。
/// 工位身份、流程、设备和界面宿主配置由上层工位模型持有。
/// </summary>
public class StationTestSettings : ObservableConfiguration
{
    /// <summary>汇总各组 LIV 条件的 Vf 点，供结果字段目录使用。</summary>
    [JsonIgnore]
    [PointSource(VfPoint.SourceId, IsComputed = true)]
    public PointConditionBase[] LivVfPoints => LivConditions
        .SelectMany(condition => condition.Metering.Find(DataType.Vf)?.ConditionItems ?? [])
        .ToArray();

    /// <summary>光谱仪工作参数、加电时序和逐点条件，也是 osa 测量来源。</summary>
    [PointSource(OsaPoint.SourceId, nameof(ConditionItem.ConditionItems))]
    [PointSource(WavelengthDifferenceRule.SourceId, nameof(Conditions.SpectralCondition.WavelengthDifferenceRules))]
    public SpectralCondition? SpectralCondition { get; set => SetProperty(ref field, value); } = new();

    /// <summary>发散角工作参数、计算条件和远场加电时序。</summary>
    [JsonProperty(Required = Required.DisallowNull)]
    public DivergenceCondition DivergenceCondition { get; set; } = new();

    /// <summary>按页面顺序保存的 LIV 条件和各组计量点。</summary>
    [JsonProperty(Required = Required.DisallowNull, ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<LivCondition> LivConditions { get; set => SetProperty(ref field, value); } = [new()];

    /// <summary>LIV 结果在宿主工位中按流程节点生成。</summary>
    [JsonIgnore]
    [PointSource(LivScanResult.SourceId, IsComputed = true)]
    public PointConditionBase[] LivResultPoints => GetLivResultPoints();

    protected virtual PointConditionBase[] GetLivResultPoints() => [];

    [JsonProperty(Required = Required.DisallowNull, ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<EaCondition> EaConditions { get; set => SetProperty(ref field, value); } = [new()];
    [JsonProperty(Required = Required.DisallowNull, ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<SoaCondition> SoaConditions { get; set => SetProperty(ref field, value); } = [new()];

    /// <summary>条件序号从 1 开始，与参数页页签顺序一致。</summary>
    public LivCondition GetLivCondition(int index) => GetCondition(LivConditions, index, "LIV");
    public EaCondition GetEaCondition(int index) => GetCondition(EaConditions, index, "EA");
    public SoaCondition GetSoaCondition(int index) => GetCondition(SoaConditions, index, "SOA");

    private static T GetCondition<T>(IReadOnlyList<T> conditions, int index, string kind)
    {
        if (index < 1 || index > conditions.Count)
            throw new InvalidOperationException($"{kind} 条件索引 {index} 无效，当前工位有 {conditions.Count} 组条件。");
        return conditions[index - 1];
    }

    /// <summary>独立的 Ir、Vr 扫描条件与有序定点列表。</summary>
    public IrVrCondition IrVrCondition { get; set; } = new();
    /// <summary>温控模式、目标温度和允许偏差。</summary>
    public TemperatureCondition TemperatureCondition { get; set; } = new();
    /// <summary>工作温度和温度校准偏移。</summary>
    public TemperatureCalibrationCondition TemperatureCalibration { get; set; } = new();
    /// <summary>随型号保存的工位系统校准参数。</summary>
    public CalibrationCondition Calibration { get; set; } = new();

    /// <summary>在独立的工位快照上验证并整理测量顺序，供动作直接读取配置列表。</summary>
    public void PrepareForRun()
    {
        Validate();
        foreach (var group in Graph().OfType<ConditionItem>().ToArray())
        {
            var ordered = group.ConditionItems.OrderBy(point => point.Index).ToArray();
            if (!group.ConditionItems.SequenceEqual(ordered))
                group.ConditionItems = [.. ordered];
        }
    }

    /// <summary>
    /// 统一校验工位下各测试条件与配置图结构；返回所有结构化校验错误。
    /// </summary>
    public IEnumerable<ConditionValidationIssue> ValidateConditions()
    {
        if (LivConditions.Any(condition => condition is null)
            || EaConditions.Any(condition => condition is null)
            || SoaConditions.Any(condition => condition is null))
        {
            yield return new("Station", "", "LIV、EA 或 SOA 条件列表包含空项。");
            yield break;
        }

        // 先按顺序校验多组索引型条件，再校验工位级单项条件；新增条件实现 IConditionValidatable 后加入即可。
        foreach (IEnumerable<IConditionValidatable> collection in new IEnumerable<IConditionValidatable>[]
                 { LivConditions, EaConditions, SoaConditions })
        {
            var index = 1;
            foreach (var item in collection)
            {
                foreach (var issue in item.ValidateCondition(index))
                    yield return issue;
                index++;
            }
        }

        IConditionValidatable?[] singles =
        [
            SpectralCondition,
            DivergenceCondition,
            IrVrCondition,
            TemperatureCondition ??= new(),
            TemperatureCalibration ??= new()
        ];
        foreach (var item in singles)
        {
            if (item is null) continue;
            foreach (var issue in item.ValidateCondition())
                yield return issue;
        }

        foreach (var value in Graph())
        {
            if (value is double number && !double.IsFinite(number)
                || value is float single && !float.IsFinite(single))
                yield return new("Station", "", "测试配置包含非有限数值。");
            if (value is Enum enumeration && !Enum.IsDefined(enumeration.GetType(), enumeration))
                yield return new("Station", "", $"测试配置的枚举 {enumeration.GetType().Name} 无效。");
            if (value is InstrumentRange range && string.IsNullOrWhiteSpace(range.Unit))
                yield return new("Station", "", "仪表档位的单位不能为空。");
            if (value is Condition metering)
            {
                if (metering.Items is null)
                    yield return new("Station", "", "计量类别集合不能为空。");
                else
                {
                    var types = new HashSet<DataType>();
                    foreach (var group in metering.Items)
                    {
                        if (!types.Add(group.Type))
                            yield return new("Station", "", "计量配置包含空类别或重复类别。");
                        if (group.Type == DataType.Osa)
                            yield return new("Station", "", "光谱条件应使用工位独立的光谱配置。");
                    }
                }
            }
            if (value is ConditionItem condition)
            {
                if (condition.ConditionItems is null)
                    yield return new("Station", "", $"类别 {condition.Type} 的条件集合不能为空。");
                else
                {
                    var ids = new HashSet<Guid>();
                    foreach (var point in condition.ConditionItems)
                        if (point.PointId == Guid.Empty || !ids.Add(point.PointId))
                            yield return new("Station", "", $"类别 {condition.Type} 包含空点、空身份或重复身份。");
                }
            }
        }
    }

    /// <summary>自动检查对象图内的数值和枚举；点身份及类别唯一性在配置边界统一检查。</summary>
    public void Validate()
    {
        if (ValidateConditions().FirstOrDefault() is { } issue)
            throw new InvalidOperationException(issue.FallbackMessage);
    }

    /// <summary>空列表表示该项测试没有配置，列表中的每个位置都必须有条件。</summary>
    public void ValidateConditionCollections()
    {
        if (LivConditions.Any(condition => condition is null)
            || EaConditions.Any(condition => condition is null)
            || SoaConditions.Any(condition => condition is null))
            throw new InvalidOperationException("LIV、EA 或 SOA 条件列表包含空项。");
    }

    // 只走可序列化的共用配置属性。根限制为基类，避免校验/复制时意外访问宿主服务或设备。
    private IEnumerable<object> Graph()
    {
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<object>();
        pending.Push(this);
        while (pending.Count > 0)
        {
            var value = pending.Pop();
            if (!visited.Add(value)) continue;
            yield return value;
            if (value is string || value.GetType().IsValueType) continue;
            if (value is IEnumerable collection)
            {
                foreach (var item in collection) if (item is not null) pending.Push(item);
                continue;
            }
            var type = ReferenceEquals(value, this) ? typeof(StationTestSettings) : value.GetType();
            if (type.Assembly != typeof(StationTestSettings).Assembly) continue;
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                if (property.GetMethod?.IsPublic == true && property.SetMethod?.IsPublic == true
                    && property.GetIndexParameters().Length == 0 && !property.IsDefined(typeof(JsonIgnoreAttribute))
                    && property.GetValue(value) is { } child)
                    pending.Push(child);
        }
    }

}
