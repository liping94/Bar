using BarChip.Flow;
using FlowEngine;
using Prism.Ioc;
using BarChip.View.Conditions;
using Newtonsoft.Json;
using BarChip.Hardware.Abstractions;

namespace BarChip.View.Services;

/// <summary>
/// 初始化 FlowEditorServices 实例。
/// </summary>
/// <param name="catalog">动作或配置目录。</param>
/// <param name="scripts">C# 脚本服务。</param>
/// <param name="actionFactory">动作实例工厂。</param>
/// <param name="runDataFactory">运行数据工厂。</param>
public sealed class FlowEditorServices(ActionCatalog catalog, CSharpScriptService scripts,
    Func<Type, IFlowAction>? actionFactory = null, Func<object>? runDataFactory = null)
{
    /// <summary>
    /// 动作或配置目录。
    /// </summary>
    public ActionCatalog Catalog { get; } = catalog;
    /// <summary>
    /// C# 脚本服务。
    /// </summary>
    public CSharpScriptService Scripts { get; } = scripts;
    /// <summary>
    /// 配置校验器。
    /// </summary>
    public FlowValidator Validator { get; } = new(catalog, scripts);
    /// <summary>
    /// 流程定义构建器。
    /// </summary>
    public FlowDefinitionBuilder Builder { get; } = new(catalog, scripts);
    /// <summary>
    /// 通过已注册工厂创建独立的流程动作实例。
    /// </summary>
    /// <param name="type">类型。</param>
    /// <returns>供当前节点独立使用的动作实例。</returns>
    public IFlowAction CreateAction(Type type) => actionFactory?.Invoke(type)
        ?? throw new InvalidOperationException(BarChip.Language.LangService.Instance.GetValue("UiNoActionFactoryConfiguredForTrialRunsRegisterFlowEditorServices"));
    /// <summary>
    /// 为本次流程执行创建独立的业务数据。
    /// </summary>
    /// <returns>供本次流程独立使用的业务数据对象。</returns>
    public object CreateRunData() => runDataFactory?.Invoke() ?? new FlowDebugData();

    /// <summary>
    /// 复制配置对象，隔离编辑状态与运行状态。
    /// </summary>
    /// <param name="source">数据来源。</param>
    /// <returns>当前对象的副本。</returns>
    public static T CaptureSnapshot<T>(T source) where T : class
    {
        var settings = new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Auto };
        return JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(source, settings), settings)!;
    }

    /// <summary>
    /// 在界面线程捕获工位配置快照，再交给运行线程；不与编辑器共享参数对象。
    /// </summary>
    /// <param name="station">工位。</param>
    /// <param name="actionFactory">动作实例工厂。</param>
    /// <param name="progress">执行进度。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>按连接顺序构建的可执行工位定义。</returns>
    public StationDefinition BuildStation(StationCondition station, Func<Type, IFlowAction> actionFactory,
        IProgress<FlowNodeRunProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var snapshot = CaptureSnapshot(station);
        return Builder.BuildStation(snapshot.FlowConfiguration ?? FlowConfiguration.CreateEmpty(),
            snapshot.Info?.Description is { Length: > 0 } name ? name : BarChip.Language.LangService.Instance.Format("UiStation0", snapshot.Id), actionFactory, snapshot, progress, cancellationToken);
    }

    /// <summary>
    /// 登记服务、数据来源或驱动工厂。
    /// </summary>
    /// <param name="registry">服务注册容器。</param>
    /// <param name="assemblies">用于发现动作的程序集。</param>
    public static void Register(IContainerRegistry registry, params System.Reflection.Assembly[] assemblies)
    {
        if (registry.IsRegistered<FlowEditorServices>()) return;
        OperationStartupMetrics.Mark("flow-catalog-start");
        var catalog = new ActionCatalog(assemblies);
        OperationStartupMetrics.Mark("flow-catalog-ready");
        registry.RegisterSingleton<FlowEditorServices>(provider =>
        {
            OperationStartupMetrics.Mark("scripts-created");
            return new FlowEditorServices(catalog, new CSharpScriptService(registry.IsRegistered<IStationHardware>()
                ? provider.Resolve<IStationHardware>() : UnavailableStationHardware.Instance, assemblies),
            type => (IFlowAction)provider.Resolve(type),
            () => registry.IsRegistered<IFlowRunDataFactory>() ? provider.Resolve<IFlowRunDataFactory>().CreateData() : new FlowDebugData());
        });
        foreach (var action in catalog.Actions)
            registry.Register(action.ActionType, action.ActionType); // 每个节点解析为独立实例。
    }
}
