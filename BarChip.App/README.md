# BarChip.App

PSS BAR 的 WPF 启动项目，目标为 `net6.0-windows`，平台为 `AnyCPU`。Prism 使用 DryIoc 作为依赖注入容器。

`App.xaml.cs` 负责注册日志、AutoMapper、数据库工厂、主题、硬件运行时、权限会话和按需模块；完成登录后显示主窗口，退出时释放持有的服务。资源入口位于 `App.xaml`，日志配置位于 `log.json`。

数据库注册的是 `IDatabaseServiceFactory`，具体连接由业务选择。硬件配置与启动连接由 `HardwareService` 初始化，页面不应自行创建第二套运行时。权限模块目录由 `ApplicationPermissions` 登记，初始管理员密码优先读取 `PSS_BAR_ADMIN_PASSWORD`。

在解决方案根目录执行 `dotnet build BarChip.App/BarChip.App.csproj`。运行需要 Windows Desktop Runtime；脚本窗口还使用 WebView2 Runtime，真实仪器需要对应驱动。

完整启动及配置说明见 [项目首页](../README.md)，业务实现机制见 [综合技术说明](../PROJECT_GUIDE.md)。
