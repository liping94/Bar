# PermissionControl 权限模块

当前应用的权限编码以 `ApplicationPermissions.cs` 和 `BarChip.View/Settings/menus.json` 为准。新增受控页面或命令时，先参考[实际集成入口](INTEGRATION.zh-CN.md)，运维操作见[用户与角色使用指南](USAGE.zh-CN.md)。

`PermissionControl` 是一个独立的 `net6.0-windows` WPF 类库，包含：

- 模块树、用户、角色和权限规则领域模型；
- LiteDB 5.0.21 单文件数据库持久化；
- 基于用户关联角色、角色显式允许/拒绝和向下继承的权限计算；
- 简化后的「用户与角色」WPF 管理界面，以及模块内页签授权；
- 数据完整性校验、数据库事务、唯一索引和自动权限快照刷新。

当前主程序已接入真实登录会话、菜单及页签隐藏、Prism 导航拦截和关键执行入口鉴权。日常使用与当前集成说明请阅读 [INTEGRATION.zh-CN.md](INTEGRATION.zh-CN.md)。下文保留底层权限模型与 API 说明；原三页模块配置界面已由「用户」「角色」双页界面替代。

界面样式统一位于 `Resources/Styles`。主程序通过 `BarChip.View/Resources/Resources.xaml` 加载；独立宿主需在应用资源中引用 `/BarChip.PermissionControl;component/Resources/Styles.xaml`，它会共享加载基础控件和主题。`Resources/Scopes` 只提供局部类型映射，`Views` 中不再定义样式。

## 1. 总体设计

```text
LiteDB
  permission_modules          模块树及模块属性
  permission_users            权限系统用户
  permission_roles            角色
  permission_user_roles       用户与角色关系
  permission_rules            角色与模块权限关系
          |
          v
IPermissionStore ---- DataChanged ----> StoredPermissionService
          |                                  |
          |                                  v
          |                         内存 PermissionService
          v                                  |
PermissionManagementView                     v
                                    HasPermission(userId, code)
```

`LiteDbPermissionStore` 是唯一数据库入口。配置保存成功后触发 `DataChanged`，`StoredPermissionService` 重新建立不可变内存快照。正常权限判断不访问磁盘。

## 2. 模块是什么

模块不是程序集或 C# 项目，而是“一项可以独立授权的产品能力”。模块通过 `ParentId` 组成树。

### 2.1 模块类型

| 类型 | 用途 | 示例 |
| --- | --- | --- |
| `Directory` | 组织子模块，本身通常不导航 | 系统管理、测试管理 |
| `Page` | 一个菜单、页面或导航目标 | 权限配置、系统校准 |
| `Action` | 页面中的敏感操作 | 添加用户、删除用户、修改参数 |

不要给每个文本框或普通布局元素创建模块。只有需要控制“能否看见、能否进入、能否执行”的产品能力才需要模块。

### 2.2 模块属性

| 属性 | 是否必填 | 说明 |
| --- | --- | --- |
| `Id` | 是 | LiteDB 主键，由配置界面生成，保存后不要修改 |
| `Code` | 是 | 唯一、稳定的业务编码；权限判断使用它，不使用中文名称 |
| `Name` | 是 | 显示名称，可以修改和本地化 |
| `Type` | 是 | `Directory`、`Page` 或 `Action` |
| `ParentId` | 否 | 父模块 Id；为空表示根节点；`Action` 不能拥有子节点 |
| `NavigationTarget` | 否 | Prism 导航名、View 名或应用自定义路由 |
| `IconKey` | 否 | 宿主 WPF 资源字典中的图标键 |
| `Description` | 否 | 模块用途及授权边界说明 |
| `SortOrder` | 是 | 同级排序，数值越小越靠前 |
| `IsEnabled` | 是 | 停用模块会同时停用全部后代模块 |

`Code` 是业务协议，不属于不良硬编码。问题在于把同一个编码散落在多个 ViewModel 中。菜单应直接使用数据库/配置中的 `Code`；确实需要在命令中引用的操作编码，应集中放在宿主项目的 `ModuleCodes` 常量类中。

### 2.3 当前项目建议模块

根据当前 `menus.json` 和已注册 View，建议先在配置界面录入以下模块。它们只是建议，不在类库中写死。

| Code | Name | Type | Parent | NavigationTarget |
| --- | --- | --- | --- | --- |
| `Test` | 测试管理 | Directory | - | - |
| `Test.Operation` | 测试操作 | Page | `Test` | `OperationView` |
| `Test.Parameters` | 测试参数 | Page | `Test` | `TestSettingView` |
| `System` | 系统管理 | Directory | - | - |
| `System.Settings` | 系统配置 | Page | `System` | `SystemSettingView` |
| `System.Calibration` | 系统校准 | Page | `System` | `CalibrationView` |
| `Security` | 安全管理 | Directory | - | - |
| `Security.Permissions` | 权限配置 | Page | `Security` | `PermissionManagementView` |
| `Security.Users.Add` | 添加用户 | Action | `Security.Permissions` | - |
| `Security.Users.Delete` | 删除用户 | Action | `Security.Permissions` | - |

以后增加页面时，先判断它是否需要独立授权；需要时在模块配置页增加记录，并把 `NavigationTarget` 对应到实际 View。

## 3. 用户、角色和权限如何存储

### 3.1 用户

`permission_users` 存储 `Id`、`UserName`、`DisplayName`、`IsEnabled` 和 `IsSuperAdministrator`。它不存储密码，也不负责身份认证。

登录系统认证成功后，使用同一个用户 Id 同步到权限数据库：

```csharp
permissionStore.UpsertUser(new UserAccount(
   loginResult.UserId,
   loginResult.UserName,
   loginResult.DisplayName,
   IsEnabled: true));
```

权限库中的 `UserAccount.Id` 必须和登录后传给 `HasPermission` 的 Id 完全对应。

### 3.2 角色

用户可以关联多个角色。角色适合表达岗位权限，例如“操作员”“管理员”“只读审计员”。停用角色后，该角色的允许和拒绝规则全部不参与计算，但数据仍保留。

### 3.3 用户如何获得模块权限

用户不直接配置模块权限，只通过 `permission_user_roles` 关联一个或多个角色。真正的模块授权关系持久化在 `permission_rules`，并且新模型只为角色写入规则：

```text
SubjectType = Role
SubjectId   = 角色 Id
ModuleId    = 模块 Id
Effect      = Allow 或 Deny
AppliesToDescendants = 是否作用到全部后代
```

用户角色页的“保存用户角色”会在一个事务中替换当前用户的全部角色关系，并清理旧版本可能遗留的用户直接模块规则。这样权限来源始终是角色，审计时只需要看“用户拥有哪些角色”和“角色拥有哪些模块”。

## 4. 权限判定规则

`Authorize(userId, moduleCode)` 按以下顺序执行：

1. 用户不存在或停用：拒绝。
2. 模块不存在：拒绝。
3. 模块自身或任一父模块停用：拒绝。
4. 启用的超级管理员：允许访问全部启用模块。
5. 收集用户关联的所有启用角色规则。
6. 收集目标模块自身规则，以及标记 `AppliesToDescendants=true` 的祖先规则。
7. 命中任一 `Deny`：拒绝。
8. 没有拒绝且命中至少一个 `Allow`：允许。
9. 没有允许规则：默认拒绝。

普通用户遵循“默认拒绝、拒绝优先”。例如一个角色允许“权限配置”及后代，而另一个角色拒绝“删除用户”，最终删除操作被拒绝。

## 5. LiteDB 配置

类库使用稳定版 LiteDB `5.0.21`。数据库路径、密码、连接方式和集合名均可配置，没有写死到仓储实现中。

```csharp
using BarChip.PermissionControl.Persistence;

var options = new LiteDbPermissionOptions(
   databasePath: permissionDatabasePathFromYourConfiguration,
   connectionMode: LiteDbConnectionMode.Direct,
   password: permissionDatabasePasswordFromSecureStorage);

IPermissionStore permissionStore = new LiteDbPermissionStore(options);
IPermissionService permissionService = new StoredPermissionService(permissionStore);
```

桌面应用通常使用 `Direct`。只有多个进程必须同时打开同一个文件时才使用开销更高的 `Shared`。

自定义集合名：

```csharp
var names = new PermissionCollectionNames
{
   Modules = "app_modules",
   Users = "app_users",
   Roles = "app_roles",
   UserRoles = "app_user_roles",
   PermissionRules = "app_permission_rules"
};

var options = new LiteDbPermissionOptions(databasePath, collections: names);
```

仓储首次打开数据库时创建索引：

- 模块编码唯一索引；
- 用户登录名唯一索引；
- 角色名称唯一索引；
- 父模块、用户角色和权限主体查询索引。

数据库写入使用事务。删除用户或角色会级联清理关系；删除模块前必须先删除子模块，防止误删整棵树。

## 6. 使用配置界面

`PermissionManagementView` 包含三个页面。

### 6.1 模块配置

- 左侧维护模块树；
- 支持新增根模块、新增子模块、修改和删除；
- 防止重复 Code、自引用、父链循环、Action 包含子节点；
- 页面中的全部模块字段直接保存到 LiteDB。

### 6.2 用户角色

- 用户列表来自 LiteDB；
- 可以维护登录名、显示名、启用状态和超级管理员状态；
- 使用 HandyControl 穿梭框维护用户关联角色；
- 用户页不再显示模块权限表，模块权限统一在角色页配置。

### 6.3 角色权限

- 维护角色名称、说明和启用状态；
- 为角色配置模块 Allow/Deny 规则；
- 模块权限树以目录模块作为 Expander header，子模块显示在对应目录下面；
- 用户关联角色后自动获得角色权限。

使用 Prism 时，先在应用启动阶段把 `IPermissionStore` 注册为单例，再直接创建控件：

```csharp
containerRegistry.RegisterInstance<IPermissionStore>(permissionStore);

var view = new PermissionManagementView();
```

`PermissionManagementView` 在 XAML 中创建 `PermissionManagementViewModel`。根 ViewModel 会从 Prism 容器解析仓储，并创建模块、用户和角色三个子 ViewModel。界面的选择、保存、删除和确认逻辑均由相应 ViewModel 命令处理，代码隐藏只负责初始化控件。

非 Prism 宿主或独立测试需要在创建控件前显式配置仓储：

```csharp
PermissionControlRuntime.ConfigureStore(permissionStore);
var view = new PermissionManagementView();

// 宿主关闭且不再创建权限界面时清除；仓储仍由宿主负责释放。
PermissionControlRuntime.ClearConfiguredStore();
```

## 7. 接入当前解决方案

### 7.1 添加引用

在 Visual Studio 中：

1. “添加” -> “现有项目”，选择 `BarChip.PermissionControl/BarChip.PermissionControl.csproj`；
2. 给需要调用权限的模块添加 `PermissionControl` 项目引用。

命令行等价操作：

```powershell
dotnet sln .\BarChip.sln add .\BarChip.PermissionControl\BarChip.PermissionControl.csproj
dotnet add .\BarChip.View\BarChip.View.csproj reference .\BarChip.PermissionControl\BarChip.PermissionControl.csproj
```

如果项目引用已经存在，无需重复执行这些命令。

### 7.2 应用启动时创建单例

```csharp
var options = new LiteDbPermissionOptions(permissionDatabasePath);
var store = new LiteDbPermissionStore(options);
var service = new StoredPermissionService(store);

containerRegistry.RegisterInstance<IPermissionStore>(store);
containerRegistry.RegisterInstance<IPermissionService>(service);
containerRegistry.RegisterForNavigation<PermissionManagementView>();
```

应用退出时依次释放：

```csharp
service.Dispose();
store.Dispose();
```

### 7.3 第一个管理员

空数据库没有用户，也没有人可以进入权限配置页。首次部署时，由安装/初始化流程把已认证的指定管理员同步为超级管理员：

```csharp
if (permissionStore.GetUsers().Count == 0)
{
   permissionStore.UpsertUser(new UserAccount(
      bootstrapUserId,
      bootstrapUserName,
      bootstrapDisplayName,
      IsEnabled: true,
      IsSuperAdministrator: true));
}
```

`bootstrapUserId` 必须来自部署配置或身份系统，不要把具体账号写死在类库中。

### 7.4 对接现有菜单

当前 `BarChip.View/Settings/menus.json` 已配置业务权限编码，并与 `ApplicationPermissions` 对齐。例如：

```json
{
  "code": "System.Settings",
  "title": "HpSetting",
  "image": "Setting",
  "checkImage": "CheckSetting",
  "viewName": "SystemSettingView"
}
```

加载菜单后直接使用配置中的编码过滤，不再在 ViewModel 中重复写编码：

```csharp
var visibleMenus = menus
   .Where(menu =>
      !string.IsNullOrWhiteSpace(menu.Code) &&
      permissionService.HasPermission(currentUserId, menu.Code))
   .ToList();
```

树形菜单使用：

```csharp
IReadOnlyList<ModuleAccessNode> tree =
   permissionService.GetVisibleModuleTree(currentUserId);
```

父节点可能只为保持树结构而出现，因此导航前必须检查 `ModuleAccessNode.CanAccess`。

### 7.5 保护导航和业务操作

隐藏菜单或禁用按钮只是界面表现，真正执行导航、删除、参数修改时必须再次判断：

```csharp
if (!permissionService.HasPermission(currentUserId, moduleCode))
   return;

manager.RequestNavigate(RegionConstant.MainRegion, navigationTarget);
```

对于操作型权限，把编码集中到宿主项目单一文件：

```csharp
public static class ModuleCodes
{
   public const string DeleteUser = "Security.Users.Delete";
}
```

不要在多个 ViewModel 中分别重复该字符串。

## 8. 直接使用仓储 API

新增模块：

```csharp
permissionStore.UpsertModule(new ModuleDefinition(
   Id: Guid.NewGuid().ToString("N"),
   Code: "Security.Users.Delete",
   Name: "删除用户",
   Type: ModuleType.Action,
   ParentId: userManagementModuleId,
   Description: "删除用户账号和对应权限关系"));
```

保存用户角色关系：

```csharp
permissionStore.ReplaceUserRoles(userId, roleIds);
```

查询判定原因：

```csharp
AuthorizationResult result =
   permissionService.Authorize(userId, "Security.Users.Delete");

logger.Info(new
{
   result.IsAllowed,
   result.Reason,
   result.MatchedRules
});
```

## 9. 构建和验证

构建类库：

```powershell
dotnet build .\BarChip.PermissionControl\BarChip.PermissionControl.csproj --configuration Release
```

权限修改后，使用开发账号和独立数据库人工检查：

- LiteDB 文件关闭重开后的模块、用户、角色和权限持久化；
- 角色授权、角色显式拒绝、继承和默认拒绝；
- 数据库提交后的内存权限自动刷新；
- 重复模块编码、模块树循环、无效规则和父模块删除保护；
- 用户拥有哪些角色、角色拥有哪些模块权限确实存入数据库；
- WPF 配置控件在 STA 线程中加载并读取数据库。

项目跟随解决方案使用 `.NET 6`，SDK 与语言版本固定，包版本统一在根目录集中管理。

## 10. 主要文件

| 文件 | 职责 |
| --- | --- |
| `Models/ModuleDefinition.cs` | 模块属性和树关系 |
| `Abstractions/IPermissionStore.cs` | 持久化边界 |
| `Persistence/LiteDbPermissionStore.cs` | LiteDB 事务、索引和增删改查 |
| `PermissionService.cs` | 纯内存权限算法 |
| `StoredPermissionService.cs` | 数据库变更后的快照刷新 |
| `PermissionControlRuntime.cs` | XAML 无参 ViewModel 与 Prism/非 Prism 宿主的仓储连接入口 |
| `Views/PermissionManagementView.xaml` | 完整权限配置界面 |
| `ViewModels/PermissionManagementViewModel.cs` | 对话框根 ViewModel 和子页面组合 |
| `ViewModels/*ManagementViewModel.cs` | 模块、用户和角色的状态、命令及数据库操作 |
| `Resources/*.xaml` | 可见文案、颜色和控件样式 |

LiteDB 官方资料：

- NuGet 稳定版：https://www.nuget.org/packages/LiteDB/5.0.21
- 连接字符串：https://www.litedb.org/docs/connection-string/
- 集合：https://www.litedb.org/docs/collections/
- 索引：https://www.litedb.org/docs/indexes/


项目全貌、页面鉴权与导航的关系见 [综合技术说明](../PROJECT_GUIDE.md)。当前用户操作说明见 [使用指南](USAGE.zh-CN.md)。

### Growl 异步确认

所有原消息框确认入口统一调用 `PermissionConfirmation.ConfirmAsync`，通过 `HomePage` Token 和 HandyControl `Growl.Ask` 的回调异步返回结果。主窗口将弹窗注册在 `DialogContainer`，共享 Growl 面板位于容器上方，等待期间只禁用编辑，确认按钮仍可点击。保存已分配给用户的角色时，确认后提交并刷新权限，取消时保留草稿。切换选择时先恢复原选项，确认后才离开草稿。视图卸载或权限会话变化时仅移除当前待确认的 Growl 实例。旧用户、角色、模块管理的删除命令在确认后核对选中项。新增确认操作应复用该入口，并处理离页取消及确认后的权限检查。
