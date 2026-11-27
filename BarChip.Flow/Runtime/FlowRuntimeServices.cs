using BarChip.Flow.Configuration;
using BarChip.Flow.Metadata;
using BarChip.Flow.Scripting;
using FlowEngine;

namespace BarChip.Flow.Runtime;

/// <summary>
/// 编辑器试运行与生产运行共用的流程能力，由宿主提供动作和运行数据工厂。
/// </summary>
/// <param name="catalog">已发现的动作目录。</param>
/// <param name="scripts">脚本编译与执行服务。</param>
/// <param name="actionFactory">为每个节点创建独立动作的工厂。</param>
/// <param name="runDataFactory">为每次试运行创建业务数据的工厂。</param>
public sealed class FlowRuntimeServices(ActionCatalog catalog, CSharpScriptService scripts,
    Func<Type, IFlowAction> actionFactory, Func<object?>? runDataFactory = null)
{
    /// <summary>可用动作及其参数元数据。</summary>
    public ActionCatalog Catalog { get; } = catalog;

    /// <summary>脚本编译与执行服务。</summary>
    public CSharpScriptService Scripts { get; } = scripts;

    /// <summary>流程图与参数校验入口。</summary>
    public FlowValidator Validator { get; } = new(catalog, scripts);

    /// <summary>按连接顺序创建执行定义。</summary>
    public FlowDefinitionBuilder Builder { get; } = new(catalog, scripts);

    // 缺少工厂时在宿主组合阶段失败，避免运行到开始节点才发现注册遗漏。
    private readonly Func<Type, IFlowAction> _actionFactory = actionFactory
        ?? throw new ArgumentNullException(nameof(actionFactory));

    /// <summary>为当前节点创建独立动作，不缓存带参数的动作实例。</summary>
    public IFlowAction CreateAction(Type type) => _actionFactory(type);

    /// <summary>自定义工厂优先；宿主可为本次试运行提供带参数快照的默认数据。</summary>
    public object CreateRunData(Func<object>? fallbackFactory = null)
        => runDataFactory?.Invoke() ?? fallbackFactory?.Invoke() ?? new FlowDebugData();
}
