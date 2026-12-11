using BarChip.Common.Models;
using BarChip.Flow.Configuration;

namespace BarChip.Flow.Operation;

/// <summary>
/// 允许工位动作在准备阶段校验所属流程节点与测试条件的匹配性。
/// </summary>
public interface IStationFlowNodeValidator
{
    /// <summary>
    /// 校验流程节点与工位测试设置是否一致，无效时抛出 <see cref="InvalidOperationException"/>。
    /// </summary>
    void ValidateNode(FlowNode node, StationTestSettings settings);
}

/// <summary>
/// 整根 Bar 成功完成后执行的延迟动作上下文，按类型安全传递宿主准备的数据。
/// </summary>
public sealed class BarCompletionContext(BarTestRun run)
{
    private readonly Dictionary<Type, object> _items = new();

    /// <summary>本次已完成测试的 Bar 轮次。</summary>
    public BarTestRun Run { get; } = run ?? throw new ArgumentNullException(nameof(run));

    /// <summary>存入供延迟动作消费的上下文数据。</summary>
    public BarCompletionContext With<T>(T value) where T : notnull
    {
        _items[typeof(T)] = value;
        return this;
    }

    /// <summary>按类型获取上下文数据；未存入时返回 null。</summary>
    public T? Get<T>() where T : class => _items.TryGetValue(typeof(T), out var value) ? value as T : null;
}

/// <summary>
/// 在整根 Bar 成功完成后统一执行的延迟动作契约（如整 Bar CSV 导出、汇总上报）。
/// </summary>
public interface IDeferredBarAction
{
    /// <summary>
    /// 在整根 Bar 完成后执行后处理逻辑，返回可选的结果说明或输出路径。
    /// </summary>
    Task<string?> ExecuteAfterBarAsync(BarCompletionContext context, CancellationToken cancellationToken);
}

/// <summary>
/// 记录本次运行路线中需要延迟到整根 Bar 完成后执行的动作节点请求。
/// </summary>
/// <param name="NodeId">首次经过的流程节点标识。</param>
/// <param name="ActionId">动作目录中的稳定标识。</param>
public sealed record DeferredBarActionRequest(Guid NodeId, string ActionId);
