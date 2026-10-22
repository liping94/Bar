using BarChip.Flow;
using FlowEngine;
using Prism.Ioc;
using BarChip.View.Conditions;
using Newtonsoft.Json;
using BarChip.Hardware.Abstractions;

namespace BarChip.View.Services;

public sealed class FlowEditorServices(ActionCatalog catalog, CSharpScriptService scripts,
    Func<Type, IFlowAction>? actionFactory = null, Func<object>? runDataFactory = null)
{
    public ActionCatalog Catalog { get; } = catalog;
    public CSharpScriptService Scripts { get; } = scripts;
    public FlowValidator Validator { get; } = new(catalog, scripts);
    public FlowDefinitionBuilder Builder { get; } = new(catalog, scripts);
    public IFlowAction CreateAction(Type type) => actionFactory?.Invoke(type)
        ?? throw new InvalidOperationException("试运行未配置 Action 工厂，请通过应用容器注册 FlowEditorServices。");
    public object CreateRunData() => runDataFactory?.Invoke() ?? new FlowDebugData();

    public static T CaptureSnapshot<T>(T source) where T : class
    {
        var settings = new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Auto };
        return JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(source, settings), settings)!;
    }

    /// <summary>在界面线程捕获工位配置快照，再交给运行线程；不与编辑器共享参数对象。</summary>
    public StationDefinition BuildStation(StationCondition station, Func<Type, IFlowAction> actionFactory,
        IProgress<FlowNodeRunProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var snapshot = CaptureSnapshot(station);
        return Builder.BuildStation(snapshot.FlowConfiguration ?? FlowConfiguration.CreateEmpty(),
            snapshot.Info?.Description is { Length: > 0 } name ? name : $"工位 {snapshot.Id}", actionFactory, snapshot, progress, cancellationToken);
    }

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
