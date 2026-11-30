using BarChip.Flow.Actions;
using BarChip.Flow.Operation;
using BarChip.Flow.Preflight;
using BarChip.Flow.Runtime;
using BarChip.View.Services.Devices;
using BarChip.View.Services.Diagnostics;
using Prism.Ioc;
using Prism.Modularity;

namespace BarChip.View.Profiles;

/// <summary>生产运行和流程编辑器共同使用的按需模块。</summary>
public sealed class FlowRuntimeModule : IModule
{
    /// <summary>先注册动作工厂，再注册执行服务；进入首页时不扫描动作目录。</summary>
    public void RegisterTypes(IContainerRegistry containerRegistry)
    {
        containerRegistry.RegisterSingleton<IPreflightDevices, ProductionPreflightDevices>();
        FlowServiceRegistration.Register(containerRegistry, typeof(StartAction).Assembly, typeof(FlowRuntimeModule).Assembly);
        containerRegistry.RegisterSingleton<OperationExecutionService>(provider =>
        {
            OperationStartupMetrics.Mark("execution-created");
            return new OperationExecutionService(provider.Resolve<FlowRuntimeServices>());
        });
    }

    /// <summary>模块加载只完成注册，由生产入口或试运行入口创建流程。</summary>
    public void OnInitialized(IContainerProvider containerProvider) { }
}
