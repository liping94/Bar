using BarChip.View.Services.Devices;
using BarChip.View.Services.Operation;
using BarChip.View.Services.Stations;
using BarChip.View.Store;
using BarChip.View.Views;
using Prism.Ioc;
using Prism.Modularity;

namespace BarChip.View.Profiles;

public static class PrismModuleNames
{
   // 模块名统一放在这里，导航调用方不直接写字符串。
   // 这样后续模块类重命名时，只需要维护这一处，避免 LoadModule 的字符串和模块目录不一致。
   public const string MainNavigationModule = nameof(MainNavigationModule);
   public const string ConditionNavigationModule = nameof(ConditionNavigationModule);
   public const string SystemNavigationModule = nameof(SystemNavigationModule);
   public const string LogQueryModule = nameof(LogQueryModule);
   public const string FlowRuntimeModule = nameof(FlowRuntimeModule);
}

/// <summary>
/// 初始化 OnDemandModuleLoader 实例。
/// </summary>
/// <param name="moduleManager">Prism 模块管理器。</param>
/// <param name="catalog">动作或配置目录。</param>
public sealed class OnDemandModuleLoader(IModuleManager moduleManager,IModuleCatalog catalog)
{
   /// <summary>
   /// 加载指定模块或配置。
   /// </summary>
   /// <param name="moduleName">权限模块名称。</param>
   public void Load(string moduleName)
   {
      // 从 Catalog 中找到对应的模块信息
      var module = catalog.Modules.FirstOrDefault(m => m.ModuleName == moduleName);
        
      if (module == null) return;

      // 只有当状态为 Initialized 以外时才执行加载
      // Initialized 表示 RegisterTypes 和 OnInitialized 已经运行完毕
      if (module.State == ModuleState.Initialized)
         return;

      moduleManager.LoadModule(moduleName);
   }
}

public class MainNavigationModule : IModule
{
   /// <summary>
   /// 向容器注册页面及其依赖服务。
   /// </summary>
   /// <param name="containerRegistry">服务注册容器。</param>
   public void RegisterTypes(IContainerRegistry containerRegistry)
   {
      // 主区域页面放在一个独立模块里。
      // 这些 View 只在首页菜单导航时才需要，所以不在应用启动阶段注册。
      // RegisterForNavigation 只注册导航映射，不会立即创建 View 实例；
      // View 实例会在 RequestNavigate 到对应名称时由 Prism 创建。
      containerRegistry.RegisterForNavigation<OperationView>();
      containerRegistry.RegisterSingleton<IOperationExecutionFactory, OperationExecutionFactory>();
      containerRegistry.RegisterSingleton<LineMaterialService>();
      containerRegistry.RegisterForNavigation<TestSettingView>();
      containerRegistry.RegisterSingleton<ViewModels.TestSettingViewModel>();
      containerRegistry.RegisterForNavigation<PlanConfigurationView, ViewModels.PlanConfigurationViewModel>();
      containerRegistry.RegisterForNavigation<CsvTemplateDesignerView>();
      containerRegistry.RegisterForNavigation<ProductionPreflightView, ViewModels.ProductionPreflightViewModel>();
      containerRegistry.RegisterForNavigation<StationConfigurationView>();
      containerRegistry.RegisterSingleton<StationSelectionStore>();
      containerRegistry.RegisterForNavigation<SystemSettingView>();
      containerRegistry.RegisterSingleton<TemperatureCalibrationService>();
      containerRegistry.Register<ViewModels.CalibrationViewModel>(provider => new ViewModels.CalibrationViewModel(
          provider.Resolve<Store.AppContext>(), provider.Resolve<TemperatureCalibrationService>()));
      containerRegistry.RegisterForNavigation<CalibrationView>();
   
   }

   /// <summary>
   /// 处理模块初始化完成通知，当前无需额外操作。
   /// </summary>
   /// <param name="containerProvider">依赖服务解析容器。</param>
   public void OnInitialized(IContainerProvider containerProvider)
   {
      // 不在这里调用 RegisterViewWithRegion。
      // RegisterViewWithRegion 会把 View 绑定到区域，区域可用后可能自动创建默认视图；
      // 本项目希望由菜单选择显式触发导航，从而避免启动时就创建主区域页面。
   }
}

public class SystemNavigationModule : IModule
{
   /// <summary>
   /// 向容器注册页面及其依赖服务。
   /// </summary>
   /// <param name="containerRegistry">服务注册容器。</param>
   public void RegisterTypes(IContainerRegistry containerRegistry)
   {
      containerRegistry.RegisterForNavigation<DataBaseView>();
      containerRegistry.RegisterSingleton<Data.DatabaseConfigurationFile>(() => new Data.DatabaseConfigurationFile());
      containerRegistry.RegisterSingleton<ViewModels.DataBaseViewModel>();
      containerRegistry.RegisterForNavigation<HardwareView>();
      containerRegistry.RegisterForNavigation<MachineTestSettingsView, ViewModels.MachineTestSettingsViewModel>();
      containerRegistry.RegisterForNavigation<DataStorageView, ViewModels.DataStorageViewModel>();
      containerRegistry.RegisterSingleton<ParameterTransferService>(() => new ParameterTransferService());
      containerRegistry.RegisterForNavigation<ParameterTransferView, ViewModels.ParameterTransferViewModel>();
   }

   /// <summary>
   /// 处理模块初始化完成通知，当前无需额外操作。
   /// </summary>
   /// <param name="containerProvider">依赖服务解析容器。</param>
   public void OnInitialized(IContainerProvider containerProvider)
   {
      //var manager= containerProvider.Resolve<IRegionManager>();
      //manager?.RegisterViewWithRegion<HardwareView>(RegionConstant.SystemSetting);
   }
}

public class ConditionNavigationModule : IModule
{
   /// <summary>
   /// 向容器注册页面及其依赖服务。
   /// </summary>
   /// <param name="containerRegistry">服务注册容器。</param>
   public void RegisterTypes(IContainerRegistry containerRegistry)
   {
      // 参数设置页下的条件页面通常比较多，也更可能包含复杂控件和数据上下文。
      // 单独拆成按需模块后，只有进入 TestSettingView 并准备导航条件页时才注册这些页面。
      // 这能避免应用启动或只停留在其它主菜单时，为条件页面做不必要的容器注册。
      containerRegistry.RegisterForNavigation<CommonTestSettingsView, ViewModels.CommonTestSettingsViewModel>();
      containerRegistry.RegisterForNavigation<TestConditionView>();
      containerRegistry.RegisterForNavigation<EaConditionView>();
      containerRegistry.RegisterForNavigation<SoaConditionView>();
      containerRegistry.RegisterForNavigation<IrVrConditionView>();
      containerRegistry.RegisterForNavigation<ClassificationView>();
      containerRegistry.RegisterForNavigation<SpectralConditionView>();
      containerRegistry.RegisterForNavigation<DivergenceConditionView>();
      containerRegistry.RegisterForNavigation<TemperatureView>();
      containerRegistry.RegisterForNavigation<QualificationView>();
      containerRegistry.RegisterForNavigation<CurvilinearView>();
      containerRegistry.RegisterForNavigation<ConditionBaseView>();
      containerRegistry.RegisterForNavigation<FlowConfigurationView>();
   }

   /// <summary>
   /// 处理模块初始化完成通知，当前无需额外操作。
   /// </summary>
   /// <param name="containerProvider">依赖服务解析容器。</param>
   public void OnInitialized(IContainerProvider containerProvider)
   {
      // 条件页同样不自动注册默认区域视图。
      // 默认条件页由 TestSettingViewModel.Loaded 主动导航，这样加载时机更明确。
   }
}

