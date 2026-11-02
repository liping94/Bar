# BarChip.App

PSS BAR 的 WPF 启动项目，目标为 `net6.0-windows`，平台为 `AnyCPU`。Prism 使用 DryIoc 作为依赖注入容器。

`App.xaml.cs` 负责注册日志、AutoMapper、数据库工厂、主题、硬件运行时、权限会话和按需模块；完成登录后显示主窗口，退出时释放持有的服务。资源入口位于 `App.xaml`，日志配置位于 `log.json`。

数据库注册的是 `IDatabaseServiceFactory`，具体连接由业务选择。硬件配置与启动连接由 `HardwareService` 初始化，页面不应自行创建第二套运行时。权限模块目录由 `ApplicationPermissions` 登记，初始管理员密码优先读取 `PSS_BAR_ADMIN_PASSWORD`。

CSV 在 `RegisterTypes` 注册三个单例：`ICsvTemplateProvider` 使用当前 `AppContext.CsvTemplates`，`ICsvDocumentExport` 使用通用 `CsvExport`，`ICsvReportExporter` 使用 Flow 的 `CsvReportExporter`。动作通过构造函数注入服务；任务自己持有参数和结果，完成时传给无状态导出服务，不将任务数据注册为单例。使用方式及维护入口见 [模板字段与数据填充](../BarChip.View/模板字段与数据填充说明.md)。

在解决方案根目录执行 `dotnet build BarChip.App/BarChip.App.csproj`。运行需要 Windows Desktop Runtime；脚本窗口还使用 WebView2 Runtime，真实仪器需要对应驱动。

完整启动及配置说明见 [项目首页](../README.md)，业务实现机制见 [综合技术说明](../PROJECT_GUIDE.md)。

### 用户数据位置与备份

权限模块使用 LiteDB 的 data.db 保存用户、密码哈希及盐、角色和权限关系，与业务数据库配置无关。当前 App.xaml.cs 使用程序集 FullName（程序集标识而非文件路径）取目录，最终按工作目录解析 data.db；通常从输出目录启动时就在该目录内。删除数据库后，启动逻辑 EnsureBootstrapAdministrator 会在空库中初始化唯一的管理员；切换工作目录也可能打开另一份库。

清理输出目录前应退出程序并备份实际使用的 data.db（若有日志文件也一并保留），恢复时同样先退出程序。长期部署建议将权限库迁到独立持久化目录，并显式迁移现有数据库，避免直接改路径后创建空库。
