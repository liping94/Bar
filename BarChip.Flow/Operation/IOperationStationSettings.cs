using BarChip.Common.Models;
using BarChip.Flow.Configuration;
using BarChip.Flow.Runtime;

namespace BarChip.Flow.Operation;

/// <summary>
/// 生产执行所需的工位契约；宿主保留自己的配置类型，流程库不依赖页面模型。
/// </summary>
public interface IOperationStationSettings : IStationRuntimeSettings, IResultEvaluationSettings
{
    /// <summary>同一工位快照中的测试条件。</summary>
    StationTestSettings TestSettings { get; }

    /// <summary>当前工位的流程图配置。</summary>
    FlowConfiguration? FlowConfiguration { get; }
}
