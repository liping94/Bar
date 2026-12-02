using System.Collections;
using System.Reflection;
using BarChip.Common.Models.Conditions;
using BarChip.Common.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace BarChip.Common.Models;

/// <summary>
/// 编辑与运行共用的测试配置。普通属性只在这里或其子模型定义一次，启动时自动深拷贝。
/// 工位身份、流程、设备和界面宿主配置由上层工位模型持有。
/// </summary>
public class StationTestSettings : ObservableConfiguration
{
    /// <summary>阈值电流、Vf、功率等计量类别及其算法和条件点。</summary>
    [PointSource(VfPoint.SourceId, DataType.Vf)]
    public Condition? MeteringCondition { get; set => SetProperty(ref field, value); } = new();

    /// <summary>光谱仪工作参数、加电时序和逐点条件，也是 osa 测量来源。</summary>
    [PointSource(OsaPoint.SourceId, nameof(ConditionItem.ConditionItems))]
    [PointSource(WavelengthDifferenceRule.SourceId, nameof(Conditions.SpectralCondition.WavelengthDifferenceRules))]
    public SpectralCondition? SpectralCondition { get; set => SetProperty(ref field, value); } = new();

    /// <summary>发散角工作参数、计算条件和远场加电时序。</summary>
    [JsonProperty(Required = Required.DisallowNull)]
    public DivergenceCondition DivergenceCondition { get; set; } = new();

    /// <summary>LIV 扫描、采样时序和仪表档位。</summary>
    public LivCondition? LivCondition { get; set => SetProperty(ref field, value); } = new();

    /// <summary>LIV 结果在宿主工位中按流程节点生成。</summary>
    [JsonIgnore]
    [PointSource(LivScanResult.SourceId, IsComputed = true)]
    public PointConditionBase[] LivResultPoints => GetLivResultPoints();

    protected virtual PointConditionBase[] GetLivResultPoints() => [];

    /// <summary>EA 扫描、共用采集条件和按工位保存的测点。</summary>
    public EaCondition? EaCondition { get; set; } = new();
    /// <summary>SOA 扫描、计算区间和固定电流点。</summary>
    public SoaCondition SoaCondition { get; set; } = new();
    /// <summary>独立的 Ir、Vr 扫描条件与有序定点列表。</summary>
    public IrVrCondition IrVrCondition { get; set; } = new();
    /// <summary>温控模式、目标温度和允许偏差。</summary>
    public TemperatureCondition TemperatureCondition { get; set; } = new();
    /// <summary>工作温度和温度校准偏移。</summary>
    public TemperatureCalibrationCondition TemperatureCalibration { get; set; } = new();
    /// <summary>随型号保存的工位系统校准参数。</summary>
    public CalibrationCondition Calibration { get; set; } = new();

    /// <summary>只复制共用配置，保留点的真实派生类型和身份；排序不会改变编辑集合。</summary>
    public StationTestSettings Capture()
    {
        Validate();
        var settings = ConfigurationJson.CreateSettings();
        settings.ContractResolver = new SharedRootResolver();
        var serializer = JsonSerializer.Create(settings);
        var json = JObject.FromObject(this, serializer);
        // 根对象可能是宿主派生类型，运行侧始终使用共用根类型。
        json.Remove("$type");
        var snapshot = json.ToObject<StationTestSettings>(serializer)
            ?? throw new InvalidOperationException("无法创建运行配置快照。");
        snapshot.Validate();
        foreach (var group in snapshot.Graph().OfType<ConditionItem>())
        {
            var ordered = group.ConditionItems.OrderBy(point => point.Index).ToArray();
            group.ConditionItems = [.. ordered];
        }
        return snapshot;
    }

    /// <summary>自动检查对象图内的数值和枚举；点身份及类别唯一性在配置边界统一检查。</summary>
    public void Validate()
    {
        if (LivCondition?.GetEaScanValidationError() is { })
            throw new InvalidOperationException("LIV 的 EA 扫描轮数或偏置电压无效。");
        if (DivergenceCondition.GetValidationErrors().Any())
            throw new InvalidOperationException("发散角测试条件包含无效的工作参数、计算条件或加电时序。");
        IrVrCondition.Validate();
        if (SoaCondition.GetValidationError() is { })
            throw new InvalidOperationException("SOA 测试条件包含无效的扫描、计算或定点配置。");
        EaCondition?.ValidatePoints();
        foreach (var value in Graph())
        {
            if (value is double number && !double.IsFinite(number)
                || value is float single && !float.IsFinite(single))
                throw new InvalidOperationException("测试配置包含非有限数值。");
            if (value is Enum enumeration && !Enum.IsDefined(enumeration.GetType(), enumeration))
                throw new InvalidOperationException($"测试配置的枚举 {enumeration.GetType().Name} 无效。");
            if (value is InstrumentRange range && string.IsNullOrWhiteSpace(range.Unit))
                throw new InvalidOperationException("仪表档位的单位不能为空。");
            if (value is Condition metering)
            {
                if (metering.Items is null) throw new InvalidOperationException("计量类别集合不能为空。");
                var types = new HashSet<DataType>();
                foreach (var group in metering.Items)
                {
                    if (!types.Add(group.Type))
                        throw new InvalidOperationException("计量配置包含空类别或重复类别。");
                    if (group.Type == DataType.Osa)
                        throw new InvalidOperationException("光谱条件应使用工位独立的光谱配置。");
                }
            }
            if (value is ConditionItem condition)
            {
                if (condition.ConditionItems is null) throw new InvalidOperationException($"类别 {condition.Type} 的条件集合不能为空。");
                var ids = new HashSet<Guid>();
                foreach (var point in condition.ConditionItems)
                    if (point.PointId == Guid.Empty || !ids.Add(point.PointId))
                        throw new InvalidOperationException($"类别 {condition.Type} 包含空点、空身份或重复身份。");
            }
        }
        if (SpectralCondition is { Type: not DataType.Osa })
            throw new InvalidOperationException("光谱配置的类别与来源不一致。");
        SpectralCondition?.ValidateWavelengthDifferenceRules();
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

    private sealed class SharedRootResolver : DefaultContractResolver
    {
        protected override IList<JsonProperty> CreateProperties(Type type, MemberSerialization memberSerialization)
            => base.CreateProperties(typeof(StationTestSettings).IsAssignableFrom(type)
                ? typeof(StationTestSettings) : type, memberSerialization);
    }
}
