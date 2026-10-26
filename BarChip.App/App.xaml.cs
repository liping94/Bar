using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using AutoMapper;
using BarChip.Common;
using BarChip.Language;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using BarChip.PermissionControl;
using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Models;
using BarChip.PermissionControl.Persistence;
using Prism.Ioc;
using Prism.Modularity;
using Prism.Services.Dialogs;
using Prism.DryIoc;
using Serilog;
using BarChip.View.Profiles;
using BarChip.View.Services;
using BarChip.Data;
using BarChip.Data.Abstractions;
using BarChip.Hardware;
using BarChip.Hardware.Abstractions;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.App
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : PrismApplication
    {
        private IPermissionService? _permissionService;
        private IPermissionStore? _permissionStore;
        private DatabaseServiceFactory? _databaseFactory;
        private readonly ThemeService _themeService = new();
        private readonly HardwareDriverRegistry _hardwareDrivers = HardwareDriverRegistry.CreateBuiltIn();
        private readonly HardwareService _hardwareService;

        public App()
        {
            _hardwareService = new HardwareService(new HardwareRuntimeService(_hardwareDrivers));
        }

        protected override void RegisterTypes(IContainerRegistry containerRegistry)
        {
            //创建logger
            var configuration = new ConfigurationBuilder().SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("log.json", false, true).Build();
            Log.Logger = new LoggerConfiguration().ReadFrom.Configuration(configuration).CreateLogger();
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
            containerRegistry.RegisterInstance(_hardwareService);
            containerRegistry.RegisterInstance(_hardwareDrivers);
            containerRegistry.RegisterInstance<IHardwareDriverFactory>(_hardwareDrivers);
            containerRegistry.RegisterInstance(_hardwareService.DeviceRuntime);
            containerRegistry.RegisterSingleton<IStationHardware, StationHardwareService>();
            containerRegistry.RegisterSingleton<HardwareViewModel>();
            containerRegistry.RegisterSingleton<OnDemandModuleLoader>();
            containerRegistry.RegisterDialog<LoginView, LoginViewModel>();
            containerRegistry.RegisterDialogWindow<DialogHostView>();
            var path = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().FullName)!, "data.db");
            var options = new LiteDbPermissionOptions(path);
            var store = new LiteDbPermissionStore(options);
            var service = new StoredPermissionService(store);
            var authenticationService = new PermissionAuthenticationService(store);
            _permissionStore = store;
            _permissionService = service;
            containerRegistry.RegisterInstance<IPermissionStore>(store);
            containerRegistry.RegisterInstance<IPermissionService>(service);
            containerRegistry.RegisterInstance<IPermissionAuthenticationService>(authenticationService);

            EnsureBootstrapAdministrator(store);
        }

        protected override Window CreateShell()
        {
            return Container.Resolve<HomePageView>();
        }

        protected override void InitializeShell(Window shell)
        {
            Current.MainWindow = shell;
        }

        protected override void ConfigureModuleCatalog(IModuleCatalog moduleCatalog)
        {
            moduleCatalog.AddModule<MainNavigationModule>(InitializationMode.OnDemand);
            moduleCatalog.AddModule<ConditionNavigationModule>(InitializationMode.OnDemand);
            moduleCatalog.AddModule<SystemNavigationModule>(InitializationMode.OnDemand);
            moduleCatalog.AddModule<FlowRuntimeModule>(InitializationMode.OnDemand);
            base.ConfigureModuleCatalog(moduleCatalog);
        }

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

        protected override async void OnStartup(StartupEventArgs e)
        {
           //RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            LangService.Instance.AutoSetLanguage();
            // 在 Prism 创建主窗口和登录弹窗之前恢复外观，避免先显示默认主题。
            await _themeService.InitializeAsync();
            base.OnStartup(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try
            {
                _hardwareService.Dispose();
                _databaseFactory?.Dispose();
                _permissionService?.Dispose();
                _permissionStore?.Dispose();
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

        private async Task InitializeHardwareAsync()
        {
            try { await _hardwareService.ConnectOnStartupAsync(); }
            catch (Exception ex)
            {
                Log.Error(ex, "初始化硬件配置失败");
                HandyControl.Controls.Growl.Error(new HandyControl.Data.GrowlInfo
                {
                    Message = $"初始化硬件配置失败：{ex.Message}", Token = "HomePage", ShowCloseButton = true
                });
            }
        }

        private void EnsureBootstrapAdministrator(IPermissionStore store)
        {
            var users = store.GetUsers();
            var adminPassword = Environment.GetEnvironmentVariable("PSS_BAR_ADMIN_PASSWORD");
            if (string.IsNullOrWhiteSpace(adminPassword))
                adminPassword = "123456";

            var adminCredential = PasswordCredential.Create(adminPassword);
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

            var admin = users.FirstOrDefault(user =>
                string.Equals(user.UserName, "Admin", StringComparison.OrdinalIgnoreCase));
            if (admin is not null && admin.Credential is null)
            {
                admin.Credential = adminCredential;
                store.UpsertUser(admin);
            }
        }
    }
}
