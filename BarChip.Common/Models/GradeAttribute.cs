using Newtonsoft.Json;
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

/// <summary>声明工位属性或其内部集合为配置点来源。</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class PointSourceAttribute(string id, string? itemsProperty = null) : Attribute
{
    public string Id { get; } = id;
    public string? ItemsProperty { get; } = itemsProperty;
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
