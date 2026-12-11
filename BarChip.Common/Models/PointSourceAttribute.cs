using Newtonsoft.Json;

namespace BarChip.Common.Models;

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
