using BarChip.Flow.Operation;
using BarChip.View.Services.Diagnostics;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Prism.Ioc;
using Prism.Modularity;

namespace BarChip.View.Profiles;

/// <summary>独立注册日志主导航页，进入页面时才解析查询服务。</summary>
public sealed class LogQueryModule : IModule
{
    public void RegisterTypes(IContainerRegistry containerRegistry)
    {
        containerRegistry.RegisterSingleton<LogQueryService>(provider => new LogQueryService(
            provider.Resolve<LogFileReader>(), () => provider.Resolve<ProductionResultStore>()));
        containerRegistry.RegisterForNavigation<LogQueryView, LogQueryViewModel>();
    }

    public void OnInitialized(IContainerProvider containerProvider) { }
}
