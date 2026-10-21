using BarChip.Flow;
using FlowEngine;
using Prism.Ioc;
using BarChip.View.Conditions;
using Newtonsoft.Json;

namespace BarChip.View.Services;

public sealed class FlowEditorServices(ActionCatalog catalog, CSharpScriptService scripts)
{
    public ActionCatalog Catalog { get; } = catalog;
    public CSharpScriptService Scripts { get; } = scripts;
    public FlowValidator Validator { get; } = new(catalog, scripts);
    public FlowDefinitionBuilder Builder { get; } = new(catalog, scripts);

    /// <summary>在界面线程捕获工位配置快照，再交给运行线程；不与编辑器共享参数对象。</summary>
    public StationDefinition BuildStation(StationCondition station, Func<Type, IFlowAction> actionFactory)
    {
        var settings = new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Auto };
        var snapshot = JsonConvert.DeserializeObject<StationCondition>(JsonConvert.SerializeObject(station, settings), settings)!;
        return Builder.BuildStation(snapshot.FlowConfiguration ?? FlowConfiguration.CreateEmpty(),
            snapshot.Info?.Description is { Length: > 0 } name ? name : $"工位 {snapshot.Id}", actionFactory, snapshot);
    }

    public static void Register(IContainerRegistry registry, params System.Reflection.Assembly[] assemblies)
    {
        var catalog = new ActionCatalog(assemblies);
        var scripts = new CSharpScriptService(assemblies);
        registry.RegisterInstance(new FlowEditorServices(catalog, scripts));
        foreach (var action in catalog.Actions)
            registry.Register(action.ActionType, action.ActionType); // 每个节点解析为独立实例。
    }
}
