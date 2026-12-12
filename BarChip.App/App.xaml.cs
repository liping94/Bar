using BarChip.Common;
using BarChip.Data;
using BarChip.Data.Abstractions;
using BarChip.Flow.Mes;
using BarChip.Hardware;
using BarChip.Hardware.Abstractions;
using BarChip.Language;
using BarChip.PermissionControl;
using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Models;
using BarChip.PermissionControl.Persistence;
using BarChip.Share.Services;
using BarChip.View.Extensions;
using BarChip.View.Profiles;
using BarChip.View.Services.Appearance;
using BarChip.View.Services.Devices;
using BarChip.View.Services.Diagnostics;
using BarChip.View.Services.Mes;
using BarChip.View.Services.Navigation;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Microsoft.Extensions.DependencyInjection;
using Prism.DryIoc;
using Prism.Ioc;
using Prism.Modularity;
using Prism.Services.Dialogs;
using Serilog;
using System.IO;
using System.Windows;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.App
{
   /// <summary>
   /// 配置应用启动、依赖服务和退出时的资源释放。
   /// </summary>
   public partial class App : PrismApplication
   {
      private IPermissionService? _permissionService;
      private IPermissionStore? _permissionStore;
      private DatabaseServiceFactory? _databaseFactory;
      private bool _bootstrapCancelled;
      private string? _parameterTransferNotice;
      private ServiceProvider? _provider;
      private readonly ThemeService _themeService = new();
      private readonly LanguagePreferenceService _languagePreference = new();
      private readonly HardwareDriverRegistry _hardwareDrivers = HardwareDriverRegistry.CreateBuiltIn();
      private readonly HardwareService _hardwareService;
      private readonly GrowlNotificationService _notificationService = new();

      /// <summary>
      /// 初始化 App 实例。
      /// </summary>
      public App()
      {
         Share.Behaviors.ToolTipPolicy.Initialize();
         GrowlNotificationService.Default = _notificationService;
         _hardwareService = new HardwareService(new HardwareRuntimeService(_hardwareDrivers));
         AppContext.Instance.BindHardware(_hardwareService);
         _hardwareService.ConfigurationGuard = new SourceRangeReferenceService(AppContext.Instance).ValidateChangeAsync;
      }

      /// <summary>
      /// 向容器注册页面及其依赖服务。
      /// </summary>
      /// <param name="containerRegistry">服务注册容器。</param>
      protected override void RegisterTypes(IContainerRegistry containerRegistry)
      {
         containerRegistry.AddLogger();
         foreach (var diagnostic in HardwareModelCatalog.BuiltIn.Diagnostics)
            Log.Warning("硬件型号加载失败 {Diagnostic}", diagnostic);
         _provider = containerRegistry.AddHttp();
         //注入mes
         containerRegistry.RegisterSingleton<IMesClient, HttpMesClient>();
         containerRegistry.RegisterInstance<INotificationService>(_notificationService);
         containerRegistry.RegisterSingleton<AccountInfo>(_ => AccountInfo.Instance);
         containerRegistry.RegisterSingleton<AppInfo>(_ => AppInfo.Instance);
         containerRegistry.RegisterSingleton<AppContext>(_ => AppContext.Instance);
         var databaseOptions = DatabaseConfiguration.Load();
         _databaseFactory = new DatabaseServiceFactory(databaseOptions);
         containerRegistry.RegisterInstance(databaseOptions);
         containerRegistry.RegisterInstance<IDatabaseServiceFactory>(_databaseFactory);
         containerRegistry.RegisterInstance(_themeService);
         containerRegistry.RegisterInstance(_languagePreference);
         containerRegistry.RegisterInstance(_hardwareService);
         containerRegistry.RegisterInstance(_hardwareDrivers);
         containerRegistry.RegisterInstance<IHardwareDriverFactory>(_hardwareDrivers);
         containerRegistry.RegisterInstance(_hardwareService.DeviceRuntime);
         containerRegistry.RegisterSingleton<IStationHardware, StationHardwareService>();
         containerRegistry.RegisterSingleton<BarChip.View.Services.Operation.IOperationRuntimeAccess,
            BarChip.View.Services.Operation.OperationRuntimeAccess>();
         // 模板页和生产流程共用当前型号的存储实例；导出服务单例只保存服务依赖。
         containerRegistry.RegisterSingleton<Flow.Export.ICsvTemplateProvider>(provider => provider.Resolve<AppContext>().CsvTemplates);
         containerRegistry.RegisterSingleton<FileOperation.Csv.ICsvDocumentExport, FileOperation.Csv.CsvExport>();
         containerRegistry.RegisterSingleton<Flow.Export.ICsvReportExporter>(provider => new Flow.Export.CsvReportExporter(
             provider.Resolve<Flow.Export.ICsvTemplateProvider>(),
             provider.Resolve<FileOperation.Csv.ICsvDocumentExport>(),
             provider.Resolve<AppContext>().DataStorage.ReadAsync));
         containerRegistry.RegisterSingleton<Flow.Export.IFilePathTemplateService>(provider =>
             new Flow.Export.FilePathTemplateService(provider.Resolve<AppContext>().DataStorage.ReadAsync));
         containerRegistry.RegisterSingleton<Flow.Operation.ProductionResultStore>();
         containerRegistry.RegisterSingleton<HardwareViewModel>();
         containerRegistry.RegisterSingleton<OnDemandModuleLoader>();
         containerRegistry.RegisterDialog<LoginView, LoginViewModel>();
         containerRegistry.RegisterDialogWindow<DialogHostView>();
         var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pss", "Storage", "data.db");
         var options = new LiteDbPermissionOptions(path);
         var store = new LiteDbPermissionStore(options);
         ApplicationPermissions.Register(store);
         var service = new StoredPermissionService(store);
         var authenticationService = new PermissionAuthenticationService(store);
         _permissionStore = store;
         _permissionService = service;
         containerRegistry.RegisterInstance<IPermissionStore>(store);
         containerRegistry.RegisterInstance<IPermissionService>(service);
         containerRegistry.RegisterInstance<IPermissionAuthenticationService>(authenticationService);
         EnsureBootstrapAdministrator(store);
         PermissionControlRuntime.ConfigureStore(store);
         PermissionSession.Current.Configure(store);
         containerRegistry.Register<Prism.Regions.IRegionNavigationContentLoader, PermissionNavigationLoader>();
      }

      /// <summary>
      /// 创建应用主窗口。
      /// </summary>
      /// <returns>应用主窗口。</returns>
      protected override Window CreateShell()
      {
         return Container.Resolve<HomePageView>();
      }

      /// <summary>
      /// 初始化应用主窗口。
      /// </summary>
      /// <param name="shell">应用主窗口。</param>
      protected override void InitializeShell(Window shell)
      {
         Current.MainWindow = shell;
      }

      /// <summary>
      /// 配置按需加载的 Prism 模块目录。
      /// </summary>
      /// <param name="moduleCatalog">Prism 模块目录。</param>
      protected override void ConfigureModuleCatalog(IModuleCatalog moduleCatalog)
      {
         moduleCatalog.AddModule<MainNavigationModule>(InitializationMode.OnDemand);
         moduleCatalog.AddModule<ConditionNavigationModule>(InitializationMode.OnDemand);
         moduleCatalog.AddModule<SystemNavigationModule>(InitializationMode.OnDemand);
         moduleCatalog.AddModule<LogQueryModule>(InitializationMode.OnDemand);
         moduleCatalog.AddModule<FlowRuntimeModule>(InitializationMode.OnDemand);
         base.ConfigureModuleCatalog(moduleCatalog);
      }

      /// <summary>
      /// 完成模块或应用初始化。
      /// </summary>
      protected override void OnInitialized()
      {
         var dialogService = Container.Resolve<IDialogService>();
         dialogService.ShowDialog(nameof(LoginView), null, r =>
         {
            if (r.Result == ButtonResult.OK)
            {
               OperationStartupMetrics.Begin();
               AccountInfo.Instance.User = r.Parameters.GetValue<UserAccount>("User");
               base.OnInitialized();
               Current.MainWindow?.Show();
               if (_parameterTransferNotice is { } notice)
               {
                  if (notice == "TransferApplied") _notificationService.Success(LangService.Instance.GetValue(notice), waitTime: 8);
                  else _notificationService.Error(LangService.Instance.GetValue(notice), waitTime: 10);
                  _parameterTransferNotice = null;
               }
               _ = InitializeHardwareAsync();
            }
            else
            {
               Current.Shutdown();
            }
         });
      }

      /// <summary>
      /// 加载启动资源并开始应用初始化。
      /// </summary>
      /// <param name="e">事件参数。</param>
      protected override async void OnStartup(StartupEventArgs e)
      {
         //RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
         // 在 Prism 创建主窗口和登录弹窗之前恢复语言和主题。
         try
         {
            // 必须先于语言、主题、权限库与测试计划的首次读取，避免服务缓存旧配置。
            var transfer = new View.Store.ParameterTransferService();
            try
            {
               if (await Task.Run(transfer.ApplyPendingAsync)) _parameterTransferNotice = "TransferApplied";
            }
            catch (Exception ex) when (!transfer.HasUnfinishedTransaction)
            {
               Log.Error(ex, "启动时导入参数失败，已保留原配置");
               transfer.CancelPendingImport();
               _parameterTransferNotice = "TransferApplyFailed";
            }
            var savedLanguage = await _languagePreference.LoadAsync();
            if (savedLanguage is null)
               LangService.Instance.AutoSetLanguage();
            else
               LangService.Instance.SwitchLang(savedLanguage);

            await _themeService.InitializeAsync();
            base.OnStartup(e);
         }
         catch (Exception ex) when (_bootstrapCancelled && ex.GetBaseException() is OperationCanceledException)
         {
            // 首次设置被用户关闭时正常退出，不把取消操作报告为启动故障。
            Shutdown();
         }
      }

      /// <summary>
      /// 释放应用服务并完成退出处理。
      /// </summary>
      /// <param name="e">事件参数。</param>
      protected override void OnExit(ExitEventArgs e)
      {
         void Release(Action action)
         {
            try { action(); } catch (Exception ex) { Log.Error(ex, "退出时释放服务失败"); }
         }
         try
         {
            Release(_hardwareService.Dispose);
            Release(PermissionSession.Current.Clear);
            Release(PermissionControlRuntime.ClearConfiguredStore);
            Release(() => _databaseFactory?.Dispose());
            Release(() => _permissionService?.Dispose());
            Release(() => _permissionStore?.Dispose());
            Release(()=>_provider?.Dispose());
            Log.CloseAndFlush();
         }
         finally
         {
            _permissionService = null;
            _permissionStore = null;
            _databaseFactory = null;
            base.OnExit(e);
         }
      }

      /// <summary>
      /// 加载硬件配置并连接允许自动连接的设备。
      /// </summary>
      /// <returns>表示异步操作完成的任务。</returns>
      private async Task InitializeHardwareAsync()
      {
         if (Flow.Runtime.RunCoordinator.Shared.IsStopping) return;
         using var cancellation = new CancellationTokenSource();
         using var registration = Flow.Runtime.RunCoordinator.Shared.Register(cancellation.Cancel);
         try { await _hardwareService.ConnectOnStartupAsync(cancellation.Token); }
         catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
         catch (Exception ex)
         {
            Log.Error(ex, "初始化硬件配置失败");
            _notificationService.Error(LangService.Instance.Format("HardwareStartupFailed", LangService.Instance.TranslateMessage(ex.Message)));
         }
      }

      /// <summary>
      /// 在权限库为空时创建初始管理员账号。
      /// </summary>
      /// <param name="store">持久化存储。</param>
      private void EnsureBootstrapAdministrator(IPermissionStore store)
      {
         if (store.GetUsers().Count != 0) return;
         var adminPassword = Environment.GetEnvironmentVariable("PSS_BAR_ADMIN_PASSWORD");
         PasswordCredential? adminCredential = null;
         if (!string.IsNullOrWhiteSpace(adminPassword))
         {
            adminCredential = PasswordCredential.Create(adminPassword);
         }
         else
         {
            var setup = new BootstrapPasswordWindow();
            setup.DataContext = new BootstrapPasswordViewModel(credential =>
            {
               adminCredential = credential;
               setup.DialogResult = true;
            });
            var previousMode = ShutdownMode;
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try
            {
               if (setup.ShowDialog() != true || adminCredential is null)
               {
                  _bootstrapCancelled = true;
                  throw new OperationCanceledException("已取消首次管理员设置。");
               }
            }
            finally { ShutdownMode = previousMode; }
         }
         store.UpsertUser(new UserAccount
         {
            Id = Guid.NewGuid().ToString("N"),
            UserName = "admin",
            DisplayName = LangService.Instance.GetValue("LvAdmin"),
            IsSuperAdministrator = true,
            IsEnabled = true,
            Credential = adminCredential
         });
      }
   }
}
