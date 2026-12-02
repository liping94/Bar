using Newtonsoft.Json;
using BarChip.Common.Models.Conditions;

namespace BarChip.Common.Models;

/// <summary>数值指标或结果集合；Id 是稳定业务身份。</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class GradeAttribute(string displayName) : Attribute
{
    public string DisplayName { get; } = displayName;
    public string Id { get; set; } = "";
    public string? Source { get; set; }
    public string Unit { get; set; } = "";
}

/// <summary>声明工位属性、工位条件的内部集合或指定计量类别为配置点来源。</summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = true)]
public sealed class PointSourceAttribute(string id, string? itemsProperty = null) : Attribute
{
    public PointSourceAttribute(string id, DataType meteringType)
        : this(id, nameof(ConditionItem.ConditionItems)) => MeteringType = meteringType;

    public string Id { get; } = id;
    public string? ItemsProperty { get; } = itemsProperty;
    public DataType? MeteringType { get; }
    /// <summary>由其他配置生成的只读来源，变化时由工位通知。</summary>
    public bool IsComputed { get; set; }
}

public interface IGradePoint { Guid PointId { get; } }

/// <summary>持久化规则使用业务标识，属性路径只在目录内部解析。</summary>
[JsonObject(MissingMemberHandling = MissingMemberHandling.Error)]
public sealed record GradeMetricTarget([property: JsonProperty(Required = Required.Always)] string MetricId, string? CollectionId = null, Guid? PointId = null);

/// <summary>结果身份由通用写入器从运行计划复制，不在结果 DTO 中随机创建。</summary>
public abstract class ResultPointBase : IGradePoint
{
    [JsonRequired]
    public Guid PointId { get; set; }
}
