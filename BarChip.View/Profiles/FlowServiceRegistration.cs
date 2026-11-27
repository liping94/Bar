using BarChip.Flow.Metadata;
using BarChip.Flow.Scripting;
using BarChip.View.Services.Diagnostics;
using System.Reflection;
using BarChip.Flow.Runtime;
using BarChip.Hardware.Abstractions;
using Prism.Ioc;
using FlowEngine;

namespace BarChip.View.Profiles;

/// <summary>
/// Prism 宿主的流程组合入口；只负责注册，不承担校验或执行业务。
/// </summary>
public static class FlowServiceRegistration
{
    /// <summary>
    /// 登记流程服务及瞬态动作，供按需流程模块统一调用。
    /// </summary>
    /// <param name="registry">应用容器。</param>
    /// <param name="assemblies">参与动作发现和脚本引用的程序集。</param>
    public static void Register(IContainerRegistry registry, params Assembly[] assemblies)
    {
        if (registry.IsRegistered<FlowRuntimeServices>()) return;
        OperationStartupMetrics.Mark("flow-catalog-start");
        var catalog = new ActionCatalog(assemblies);
        foreach (var issue in catalog.Diagnostics) System.Diagnostics.Trace.TraceWarning(issue);
        OperationStartupMetrics.Mark("flow-catalog-ready");
        registry.RegisterSingleton<FlowRuntimeServices>(provider =>
        {
            OperationStartupMetrics.Mark("scripts-created");
            return new FlowRuntimeServices(catalog,
                new CSharpScriptService(registry.IsRegistered<IStationHardware>()
                    ? provider.Resolve<IStationHardware>() : UnavailableStationHardware.Instance, assemblies),
                type => (IFlowAction)provider.Resolve(type),
                () => registry.IsRegistered<IFlowRunDataFactory>()
                    ? provider.Resolve<IFlowRunDataFactory>().CreateData() : null);
        });
        foreach (var action in catalog.Actions)
            registry.Register(action.ActionType, action.ActionType); // 每个流程节点使用独立实例。
    }
}
