using BarChip.Flow.Configuration;

namespace BarChip.Flow.Runtime;

/// <summary>一次手动调试的节点排除集合；流程结构与配方配置保持独立。</summary>
public sealed class FlowExecutionFilter(IEnumerable<Guid> excludedNodeIds)
{
    public IReadOnlySet<Guid> ExcludedNodeIds { get; } = excludedNodeIds.ToHashSet();

    public bool ShouldExecute(FlowNode node) => node.IsEnabled()
        && (node.Kind is FlowNodeKind.Start or FlowNodeKind.End || !ExcludedNodeIds.Contains(node.Id));
}
