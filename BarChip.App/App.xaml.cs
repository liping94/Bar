using AutoMapper;
using BarChip.Common;
using BarChip.Data;
using BarChip.Data.Abstractions;
using BarChip.Hardware;
using BarChip.Hardware.Abstractions;
using BarChip.Language;
using BarChip.PermissionControl;
using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Models;
using BarChip.PermissionControl.Persistence;
using BarChip.View.Profiles;
using BarChip.View.Services.Appearance;
using BarChip.View.Services.Devices;
using BarChip.View.Services.Diagnostics;
using BarChip.View.Services.Navigation;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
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
        private readonly ThemeService _themeService = new();
        private readonly LanguagePreferenceService _languagePreference = new();
        private readonly HardwareDriverRegistry _hardwareDrivers = HardwareDriverRegistry.CreateBuiltIn();
        private readonly HardwareService _hardwareService;

        /// <summary>
        /// 初始化 App 实例。
        /// </summary>
        public App()
        {
            BarChip.Share.Behaviors.ToolTipPolicy.Initialize();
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
            //创建logger
            var configuration = new ConfigurationBuilder().SetBasePath(System.AppContext.BaseDirectory)
                .AddJsonFile("log.json", false, true).Build();
            var logDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pss", "Logs");
            //configuration["Serilog:WriteTo:1:Args:path"] = Path.Combine(logDirectory, "AppLog-.log");
            containerRegistry.RegisterInstance(new LogFileReader(logDirectory));
            Log.Logger = new LoggerConfiguration().ReadFrom.Configuration(configuration).CreateLogger();
            foreach (var diagnostic in HardwareModelCatalog.BuiltIn.Diagnostics)
                Log.Warning("硬件型号加载失败 {Diagnostic}", diagnostic);
            //创建ILoggerFactory 并接入Serilog
            var loggerFactory = new LoggerFactory().AddSerilog();
            //注入Logger
            containerRegistry.RegisterInstance(loggerFactory);
            //创建AutoMapperConfiguration
            var config = new MapperConfiguration(cfg =>
            {
                cfg.AddProfile<MappingProfile>();
            },NullLoggerFactory.Instance);
            //检查配置是否有效
            // config.AssertConfigurationIsValid();
            var mapper = config.CreateMapper();
            containerRegistry.RegisterSingleton<IMapper>(_ => mapper);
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
            // 模板页和生产流程共用当前型号的存储实例；导出服务单例只保存服务依赖。
            containerRegistry.RegisterSingleton<BarChip.Flow.Export.ICsvTemplateProvider>(provider => provider.Resolve<AppContext>().CsvTemplates);
            containerRegistry.RegisterSingleton<FileOperation.Csv.ICsvDocumentExport, FileOperation.Csv.CsvExport>();
            containerRegistry.RegisterSingleton<BarChip.Flow.Export.ICsvReportExporter>(provider => new BarChip.Flow.Export.CsvReportExporter(
                provider.Resolve<BarChip.Flow.Export.ICsvTemplateProvider>(),
                provider.Resolve<FileOperation.Csv.ICsvDocumentExport>(),
                provider.Resolve<AppContext>().DataStorage.ReadAsync));
            containerRegistry.RegisterSingleton<BarChip.Flow.Operation.ProductionResultStore>();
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
            if (BarChip.Flow.Runtime.RunCoordinator.Shared.IsStopping) return;
            using var cancellation = new CancellationTokenSource();
            using var registration = BarChip.Flow.Runtime.RunCoordinator.Shared.Register(cancellation.Cancel);
            try { await _hardwareService.ConnectOnStartupAsync(cancellation.Token); }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception ex)
            {
                Log.Error(ex, "初始化硬件配置失败");
                HandyControl.Controls.Growl.Error(new HandyControl.Data.GrowlInfo
                {
                    Message = LangService.Instance.Format("HardwareStartupFailed", LangService.Instance.TranslateMessage(ex.Message)), Token = "HomePage", ShowCloseButton = true
                });
            }
        }

        /// <summary>
        /// 在权限库为空时创建初始管理员账号。
        /// </summary>
        /// <param name="store">持久化存储。</param>
        private void EnsureBootstrapAdministrator(IPermissionStore store)
        {
            var users = store.GetUsers();
            if (users.Count != 0) return;
            var adminPassword = Environment.GetEnvironmentVariable("PSS_BAR_ADMIN_PASSWORD");
            PasswordCredential adminCredential;
            if (!string.IsNullOrWhiteSpace(adminPassword))
            {
                if (adminPassword.Length < 8) throw new InvalidOperationException("PSS_BAR_ADMIN_PASSWORD 至少需要 8 个字符。");
                adminCredential = PasswordCredential.Create(adminPassword);
            }
            else
            {
                var setup = new BootstrapPasswordWindow();
                var previousMode = ShutdownMode;
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                try
                {
                    if (setup.ShowDialog() != true)
                    {
                        _bootstrapCancelled = true;
                        throw new OperationCanceledException("已取消首次管理员设置。");
                    }
                    adminCredential = setup.Credential!;
                }
                finally { ShutdownMode = previousMode; }
            }
            if (users.Count == 0)
            {
                store.UpsertUser(new UserAccount
                {
                    Id = Guid.NewGuid().ToString("N").ToLower(),
                    UserName = "admin",
                    DisplayName = LangService.Instance.GetValue("LvAdmin"),
                    IsSuperAdministrator = true,
                    IsEnabled = true,
                    Credential = adminCredential
                });
                return;
            }

        }
    }
}
