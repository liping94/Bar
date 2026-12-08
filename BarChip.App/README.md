# BarChip.App

PSS BAR 的 WPF 启动项目，目标为 `net6.0-windows`，平台为 Windows x64。Prism 使用 DryIoc 作为依赖注入容器。

`App.xaml.cs` 负责注册日志、统一通知服务（`INotificationService`）、数据库工厂、主题、硬件运行时、权限会话和按需模块；完成登录后显示主窗口，退出时释放持有的服务。资源入口位于 `App.xaml`，日志配置位于 `log.json`。

新页面的 Prism 路由先接到 View 的 `Profiles` 和菜单。新增 Action 由 View 的 `FlowRuntimeModule` 组合，动作使用的应用级服务才在宿主登记。程序关闭时由 `RunCoordinator` 等待生产、试运行和设备工作退出，再释放共享资源，见[生产运行与追溯](../BarChip.Flow/生产运行与追溯.md)。

数据库注册的是 `IDatabaseServiceFactory`，具体连接由业务选择。硬件配置与启动连接由 `HardwareService` 初始化，页面不应自行创建第二套运行时。权限模块目录由 `ApplicationPermissions` 登记，初始管理员密码优先读取 `PSS_BAR_ADMIN_PASSWORD`。

CSV 在 `RegisterTypes` 注册三个单例：`ICsvTemplateProvider` 使用当前 `AppContext.CsvTemplates`，`ICsvDocumentExport` 使用通用 `CsvExport`，`ICsvReportExporter` 使用 Flow 的 `CsvReportExporter`。动作通过构造函数注入服务；任务自己持有参数和结果，完成时传给无状态导出服务，不将任务数据注册为单例。使用方式及维护入口见 [模板字段与数据填充](../BarChip.View/模板字段与数据填充说明.md)。

在解决方案根目录执行 `dotnet build BarChip.App/BarChip.App.csproj`。运行需要 Windows Desktop Runtime；脚本窗口还使用 WebView2 Runtime，真实仪器需要对应驱动。

完整启动及配置说明见 [项目首页](../README.md)，业务实现机制见 [综合技术说明](../PROJECT_GUIDE.md)。

### 用户数据位置与备份

权限库固定保存在 `%LOCALAPPDATA%/Pss/Storage/data.db`，包含用户、PBKDF2 哈希和随机盐、角色与权限关系，与业务 SQLite 分开。首次空库启动会要求设置管理员密码，也可用 `PSS_BAR_ADMIN_PASSWORD` 提供至少 8 字符的初始密码。

生产库默认使用同目录的 `ProductionRecords-v2.db`，业务表为 `BarTestRuns` 和 `TestResult`。测试计划保存在 `TestPlans`。日志及数据库配置从程序目录读取，日志写入和查询共用 `log.json` 中的 `File` 配置。备份前先正常关闭应用，等待任务及设备收尾。

更新后由应用在新库创建当前表结构，旧生产记录留在原库。已有自定义 SQLite 连接的部署应将生产连接改为新文件路径，轮次状态使用[当前的枚举值](../BarChip.Common/测试数据模型说明.md#序列化与存储)。
