# BarChip / PSS BAR

软件功能结构图见 [SOFTWARE_ARCHITECTURE.md](SOFTWARE_ARCHITECTURE.md)。

BarChip 是一个面向 Bar 芯片测试场景的 WPF 工业软件。项目采用 Prism 区域导航和按需模块加载组织页面，使用 HandyControl 构建桌面界面，内置登录、权限配置、多语言、浅色/深色主题、本地参数持久化和测试条件配置等能力。

当前解决方案统一使用 `BarChip.*` 项目命名，启动程序显示名称为 `PSS BAR`。

## 技术栈

| 类型 | 说明 |
| --- | --- |
| UI 框架 | WPF，目标框架 `net6.0-windows` |
| 应用框架 | Prism 8.1，启动项目使用 `Prism.DryIoc`，类库使用 `Prism.Wpf` |
| UI 组件 | HandyControl 3.5 |
| MVVM | Prism.Mvvm，CommunityToolkit.Mvvm |
| 本地数据 | Newtonsoft.Json，LiteDB 5.0.21，CsvHelper |
| 平台 | `BarChip.App` 当前配置为 `x86` |

> 当前使用 .NET 6。新版本 SDK 会提示 `NETSDK1138`，表示 .NET 6 已停止官方支持；升级目标框架需要整个解决方案统一规划。

## 项目结构

| 项目 | RootNamespace | 职责 |
| --- | --- | --- |
| `BarChip.App` | `PSS_BAR_WPF` | WPF 启动项目，负责 Prism 应用生命周期、容器注册、登录流程、权限服务初始化、模块目录配置。 |
| `BarChip.View` | `ViewModule` | 主界面、登录窗口、业务页面、ViewModel、Prism 导航模块、菜单配置、测试条件配置。 |
| `BarChip.Share` | `CommonResources` | 公共样式、主题、控件、矢量图标、窗口样式和共享资源字典。 |
| `BarChip.Common` | `CommonModule` | 应用基础信息、通用模型、特性和扩展方法。 |
| `BarChip.Core` | `ProcessModule` | 工位、流程、动作等核心业务抽象。详见 `BarChip.Core/README.md`。 |
| `BarChip.File` | `FileModule` | 本地 JSON 存储、CSV、INI 等文件访问能力。 |
| `BarChip.Language` | `Language` | 多语言资源和语言切换服务。 |
| `BarChip.PermissionControl` | `PermissionControl` | 用户、角色、模块权限、LiteDB 持久化和权限配置界面。详见 `BarChip.PermissionControl/README.md`。 |

## 启动流程

入口在 `BarChip.App/App.xaml.cs`。

1. `OnStartup` 自动加载系统语言，并通过 `ThemeService.LoadAsync()` 加载上次保存的主题。
2. `RegisterTypes` 注册全局单例，包括 `AccountInfo`、`AppInfo`、`AppContext`、`OnDemandModuleLoader`、登录对话框和权限服务。
3. 权限数据库使用 LiteDB，当前启动代码会创建 `data.db`，并注册 `IPermissionStore`、`IPermissionService`、`IPermissionAuthenticationService`。
4. `EnsureBootstrapAdministrator` 在空库时创建默认管理员 `admin`。默认密码来自环境变量 `PSS_BAR_ADMIN_PASSWORD`，未配置时为 `123456`。
5. `OnInitialized` 先弹出 `LoginView`。登录成功后写入 `AccountInfo.Instance.User`，再显示主窗口 `HomePageView`；取消或登录失败则关闭应用。
6. `HomePageViewModel.LoadedAsync` 读取嵌入资源 `ViewModule.Settings.menus.json`，加载主菜单，按需加载主导航模块并导航到默认页面。
7. `AppContext.InitParam` 从本地存储读取测试参数 `Param`。

## Prism 模块与导航

项目使用 Prism 区域导航，不在启动阶段创建所有页面。模块目录在 `BarChip.App/App.xaml.cs` 中配置：

```csharp
moduleCatalog.AddModule<MainNavigationModule>(InitializationMode.OnDemand);
moduleCatalog.AddModule<ConditionNavigationModule>(InitializationMode.OnDemand);
```

模块名称集中在 `BarChip.View/Profiles/ViewModelProfile.cs` 的 `PrismModuleNames` 中，调用方不要直接写模块名字字符串。

| 模块 | 注册页面 | 加载时机 |
| --- | --- | --- |
| `MainNavigationModule` | `OperationView`、`TestSettingView`、`SystemSettingView`、`UserManageView`、`CalibrationView`、`AboutUsView` | 首页首次导航或主菜单切换前 |
| `ConditionNavigationModule` | `TestConditionView`、`MeteringConditionView`、`EaConditionView`、`ClassificationView`、`SpectralConditionView`、`TemperatureView`、`QualificationView`、`CurvilinearView` | 进入参数设置页并切换条件页前 |

区域名称集中在 `BarChip.View/Constant/RegionConstant.cs`：

| 区域 | 用途 |
| --- | --- |
| `MainRegion` | 首页右侧主内容区域 |
| `ConditionRegion` | 参数设置页内部的条件页面区域 |

新增页面时遵循以下规则：

- 主菜单页面注册到 `MainNavigationModule`，并在 `BarChip.View/Settings/menus.json` 增加菜单项。
- 参数设置内部页面注册到 `ConditionNavigationModule`，并在 `TestSettingViewModel` 的条件菜单中增加条目。
- 重型或独立功能组优先拆成新的 OnDemand 模块，在导航前通过 `OnDemandModuleLoader.Load(...)` 加载。

## 菜单配置

主菜单来自 `BarChip.View/Settings/menus.json`，该文件作为嵌入资源打包：

```json
{
  "code": "",
  "title": "HpParams",
  "image": "Params",
  "checkImage": "CheckParams",
  "viewName": "TestSettingView"
}
```

字段说明：

| 字段 | 说明 |
| --- | --- |
| `code` | 权限模块编码，当前为空；接入菜单权限时应填写权限模块 Code。 |
| `title` | 多语言资源 key，例如 `HpParams`。 |
| `image` | 未选中图标资源 key，定义在 `BarChip.Share/DrawingImages.xaml`。 |
| `checkImage` | 选中图标资源 key。 |
| `viewName` | Prism 导航名，通常与 View 类名一致。 |

## 主题系统

主题代码位于 `BarChip.Share/Themes` 和 `BarChip.Share/Styles`。

| 文件 | 职责 |
| --- | --- |
| `AppTheme.cs` | 主题枚举和下拉项模型。 |
| `Light.xaml` | 浅色主题调色板。每个颜色都有中文注释。 |
| `Dark.xaml` | 深色主题调色板。每个颜色都有中文注释。 |
| `AppThemeManager.cs` | 加载主题字典、维护颜色别名、刷新 Brush 资源和阴影。 |
| `Setting.xaml` | 将颜色资源转换为全局 Brush 资源。 |
| `DrawingImages.xaml` | 共享矢量图标，图标颜色通过主题 Brush 控制。 |

主题选择入口在主窗口标题栏，行为与语言切换类似。`HomePageViewModel.ThemeSwitch` 调用 `ThemeService.SaveAsync`，主题值保存到 LocalStorage 的 `Theme` key。

维护主题时请遵守：

1. 可见颜色只写在 `Light.xaml` 和 `Dark.xaml` 中。
2. 页面和控件使用 `DynamicResource` 引用 `AppBackgroundBrush`、`SurfaceBrush`、`ControlBrush`、`TextPrimaryBrush`、`TitleBrush` 等语义资源。
3. 不要在 View 或 Style 中写散落的 `#333333`、`White`、`Black` 这类硬编码。
4. 图标统一使用 `ThemeIconBrush` 或 `OnAccentBrush`。`AppThemeManager` 会复用已有 `SolidColorBrush` 并更新 `Color`，这样已经加载的 `DrawingImage` 也能随主题刷新。
5. 左侧菜单普通态应保持透明，选中和鼠标悬浮时再显示背景；内容区的小工具按钮可以使用 `ControlBrush` 保证浅色主题下可见。

常用主题资源：

| 资源 | 用途 |
| --- | --- |
| `AppBackgroundBrush` | 应用/页面外层工作区背景 |
| `SurfaceBrush` | 主面板、主要内容容器 |
| `SurfaceAltBrush` | 次级面板、卡片、分组区域 |
| `ControlBrush` | 无边框按钮、条件页签等需要从背景中浮出的控件 |
| `InputBrush` | 文本框、密码框、下拉框等输入控件 |
| `HeaderBrush` / `HeaderTextBrush` | 窗口标题栏背景和文字 |
| `TitleBrush` | 品牌强调色、选中导航、主按钮 |
| `TextPrimaryBrush` / `TextSecondaryBrush` / `TextMutedBrush` | 主文字、次级文字、弱化文字 |
| `ThemeIconBrush` | 未选中/普通矢量图标 |
| `OnAccentBrush` | 强调色背景上的文字和图标 |

## 多语言

语言资源位于 `BarChip.Language/Languages`：

- `zh-CN.xaml`
- `en-US.xaml`

`LangService.AutoSetLanguage()` 会根据系统 UI 语言切换资源字典。主窗口的语言按钮调用 `LangService.SwitchLang(language.Code)` 立即切换。页面文案应优先使用资源 key，不要直接写死中文或英文，已有菜单标题通过 `menus.json` 的 `title` 字段映射到语言资源。

## 权限与登录

权限模块位于 `BarChip.PermissionControl`，核心能力包括：

- 用户、角色、模块、权限规则领域模型；
- LiteDB 单文件持久化；
- 用户登录认证；
- 超级管理员；
- 用户角色绑定；
- 角色模块权限配置；
- 默认拒绝、拒绝优先、祖先规则向下继承的权限判定。

主程序启动时注册：

```csharp
containerRegistry.RegisterInstance<IPermissionStore>(store);
containerRegistry.RegisterInstance<IPermissionService>(service);
containerRegistry.RegisterInstance<IPermissionAuthenticationService>(authenticationService);
```

`LoginViewModel` 通过 `IPermissionAuthenticationService` 认证用户。登录成功后，当前用户保存在 `AccountInfo.Instance.User`。

权限配置入口在主界面左下“权限配置”，打开 `PermissionManagementView`。详细权限模型、模块 Code 设计和接入业务按钮的方式见 `BarChip.PermissionControl/README.md`。

## 本地持久化

`BarChip.File/LocalStorage.cs` 提供本地 JSON 持久化：

- 存储目录：启动程序集所在目录下的 `Storage`。
- 使用 `Newtonsoft.Json`。
- 写入使用临时文件和替换方式，降低写入中断导致文件损坏的风险。
- 使用 `SemaphoreSlim` 按文件路径加锁，避免同一文件并发读写。
- `TypeNameHandling.Auto` 用于保存派生类型数据，例如测试条件集合。

当前主要 key：

| Key | 数据 |
| --- | --- |
| `Theme` | 当前主题：`Light` 或 `Dark` |
| `Param` | 测试参数 `ProcessCondition` |

## 资源字典加载顺序

应用资源入口在 `BarChip.App/App.xaml`，加载 `BarChip.View/Properties/DesignTimeResources.xaml`。该资源文件合并：

1. HandyControl 默认皮肤和主题；
2. `BarChip.Share/Styles/Setting.xaml`；
3. 按钮、单选、Expander、ContainerFrame、Window 等共享样式；
4. `BarChip.Share/DrawingImages.xaml`；
5. 视图层资源。

主题字典由 `AppThemeManager.Apply` 动态合并到 `Application.Current.Resources`。新增共享样式时，应优先引用 `Setting.xaml` 中已有语义 Brush。

## 开发约定

### 新增主菜单页面

1. 在 `BarChip.View/Views` 增加 View。
2. 在 `BarChip.View/ViewModels` 增加 ViewModel。
3. 在 `MainNavigationModule.RegisterTypes` 中 `RegisterForNavigation<TView>()`。
4. 在 `BarChip.View/Settings/menus.json` 增加菜单项。
5. 文案写入 `BarChip.Language/Languages/*.xaml`。
6. 图标优先放到 `DrawingImages.xaml`，并使用主题 Brush。

### 新增参数条件页

1. 增加条件 View / ViewModel。
2. 在 `ConditionNavigationModule.RegisterTypes` 中注册。
3. 在 `TestSettingViewModel` 的条件菜单集合中增加条目。
4. 如果需要保存参数，挂到 `AppContext.Condition` 并通过 `AppContext.SaveAsync()` 统一保存。

### 新增主题颜色

1. 同时在 `Light.xaml` 和 `Dark.xaml` 增加 `ThemeXxxColor`。
2. 每个颜色必须写中文注释，说明使用场景。
3. 在 `Setting.xaml` 增加对应 `SolidColorBrush`。
4. 在 `AppThemeManager.BrushResources` 增加映射。
5. 页面只引用 Brush，不直接引用 Color。

### 新增权限控制点

1. 在权限配置中建立稳定的模块 Code。
2. 菜单权限写入 `menus.json` 的 `code` 字段。
3. 业务按钮或命令权限建议集中维护 Code 常量，不在多个 ViewModel 中重复写字符串。
4. UI 隐藏或禁用只是表现，真正执行敏感操作前仍应调用 `IPermissionService.HasPermission(...)`。

## 构建与验证

常用命令：

```powershell
dotnet restore .\BarChip.sln
dotnet build .\BarChip.sln
```

如果应用正在 Visual Studio 调试或已启动，完整解决方案构建可能因为 `BarChip.App\bin\Debug\net6.0-windows` 下 DLL 被占用而失败。此时先关闭运行中的 `BarChip.App`，或单独构建类库：

```powershell
dotnet build .\BarChip.Share\BarChip.Share.csproj
dotnet build .\BarChip.View\BarChip.View.csproj --no-dependencies
```

当前已知常见警告：

- `NETSDK1138`：.NET 6 已结束官方支持。
- 部分 nullable 警告来自现有业务代码和权限模块，升级/修复应单独安排。

## 文档索引

| 文档 | 内容 |
| --- | --- |
| `README.md` | 解决方案级维护说明 |
| `BarChip.Core/README.md` | 工位、工位组、动作流程说明 |
| `BarChip.PermissionControl/README.md` | 权限模型、LiteDB 持久化、权限配置界面和接入方式 |
| `BarChip.View/Uc/UcMatrix/MatrixGrid.md` | MatrixGrid 控件说明 |

## 维护提醒

- 不要在界面里新增散落颜色；统一从主题资源取色。
- 不要在启动阶段主动创建未访问页面；保持 Prism 按需导航。
- 不要把权限模块 Code 和导航 ViewName 混用：Code 是授权协议，ViewName 是 Prism 导航目标。
- 不要把默认管理员密码硬编码到部署环境；生产环境应设置 `PSS_BAR_ADMIN_PASSWORD`。
- 修改共享资源字典后，至少构建 `BarChip.Share` 和 `BarChip.View` 验证 XAML 资源解析。
