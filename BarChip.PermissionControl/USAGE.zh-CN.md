# PermissionControl 使用说明与操作流程

这份文档面向第一次接触 `PermissionControl` 的开发和实施人员。它不只讲类库 API，也按当前 `PSS_BAR_WPF` 项目的实际状态说明：怎么打开权限配置界面、怎么录入模块、怎么建立角色、怎么给用户授权，以及业务代码里怎样判断权限。

## 1. 先理解它是做什么的

`PermissionControl` 是一个 WPF 权限管理类库，负责以下事情：

1. 维护可授权的功能模块树，例如“测试操作”“系统配置”“用户管理”“删除用户”。
2. 维护权限用户，但不负责密码校验和登录认证。
3. 维护角色，例如“管理员”“操作员”“只读用户”。
4. 给用户或角色配置模块权限，支持“允许”“拒绝”“包含后代”。
5. 在业务代码中通过 `IPermissionService.HasPermission(userId, moduleCode)` 判断用户是否有权限。

一句话：登录系统回答“你是谁”，`PermissionControl` 回答“你能做什么”。

## 2. 当前项目接入状态

当前解决方案里已经有这些内容：

| 位置 | 当前状态 |
| --- | --- |
| `PSS_BAR_WPF.sln` | 已包含 `PermissionControl` 和 `PermissionControl.Tests` |
| `ViewModule/ViewModule.csproj` | 已引用 `PermissionControl` |
| `PSS_BAR_WPF/App.xaml.cs` | 已注册 `IPermissionStore` 和 `IPermissionService` 单例 |
| `ViewModule/Views/HomePageView.xaml` | 左下角已有“权限配置”按钮 |
| `ViewModule/ViewModels/HomePageViewModel.cs` | `ShowPolicyAsync` 会弹出 `PermissionManagementView` |
| `ViewModule/Settings/menus.json` | 已有 `code` 字段，但当前为空 |
| `ViewModule/ViewModels/LoginViewModel.cs` | 当前只是演示登录，没有真实账号、密码和用户 Id |

也就是说，现在可以打开权限配置界面录数据，但“登录用户是谁”和“菜单按权限过滤”还没有完整接上。

## 3. 启动和进入权限配置界面

### 3.1 使用 Visual Studio

1. 打开 `PSS_BAR_WPF.sln`。
2. 将 `PSS_BAR_WPF` 设置为启动项目。
3. 还原 NuGet 包并生成解决方案。
4. 启动程序。
5. 登录弹窗出现后，当前版本点击登录即可进入主界面。
6. 在主界面左下角点击“权限配置”。
7. 弹出的窗口就是 `PermissionManagementView`，里面有三个页签：
   - `模块配置`
   - `用户角色`
   - `角色权限`

### 3.2 使用命令行验证类库

构建权限类库：

```powershell
dotnet build .\PermissionControl\PermissionControl.csproj --configuration Release
```

运行权限测试项目：

```powershell
dotnet run --project .\PermissionControl.Tests\PermissionControl.Tests.csproj --configuration Release
```

如果只看到 `.NET 6` 生命周期警告，但最后输出 `All LiteDB, permission, and WPF view checks passed.`，说明权限存储、算法和 WPF 控件加载验证通过。

## 4. 首次使用的完整流程

推荐按这个顺序做：

1. 先建模块。
2. 再建角色。
3. 给角色分配模块权限。
4. 再建用户。
5. 给用户关联角色。
6. 必要时通过额外角色表达限制或补充权限。
7. 最后在业务代码里使用 `HasPermission` 控制菜单、导航和按钮操作。

不要一上来先建用户。用户只关联角色，真正的模块权限要先在角色页配置好。

## 5. 模块配置操作流程

打开 `权限配置` 窗口后，进入 `模块配置` 页签。

### 5.1 模块是什么

这里的“模块”不是 C# 项目，也不是 DLL。它表示一个可授权的功能点。

常见模块分三类：

| 类型 | 用法 | 示例 |
| --- | --- | --- |
| 目录 | 只用来组织子模块，通常不直接打开页面 | 测试管理、系统管理 |
| 页面 | 菜单项或可导航页面 | 测试操作、系统配置、用户管理 |
| 操作 | 页面里的敏感按钮或命令 | 新建用户、删除用户、修改参数 |

### 5.2 推荐先录入这些模块

结合当前 `menus.json` 和已注册 View，建议先录入：

| Code | 名称 | 类型 | 父模块 | 导航目标 |
| --- | --- | --- | --- | --- |
| `Test` | 测试管理 | 目录 | 空 | 空 |
| `Test.Operation` | 测试操作 | 页面 | `Test` | `OperationView` |
| `Test.Parameters` | 测试参数 | 页面 | `Test` | `TestSettingView` |
| `System` | 系统管理 | 目录 | 空 | 空 |
| `System.Settings` | 系统配置 | 页面 | `System` | `SystemSettingView` |
| `System.Calibration` | 系统校准 | 页面 | `System` | `CalibrationView` |
| `Security` | 安全管理 | 目录 | 空 | 空 |
| `Security.Users` | 用户管理 | 页面 | `Security` | `UserManageView` |
| `Security.Permissions` | 权限配置 | 页面 | `Security` | `PermissionManagementView` |
| `Security.Users.Add` | 添加用户 | 操作 | `Security.Users` | 空 |
| `Security.Users.Delete` | 删除用户 | 操作 | `Security.Users` | 空 |

这里的 `Code` 很重要，后续代码判断权限时用它，不用中文名称。

### 5.3 新建根模块

1. 点击 `新建根模块`。
2. 填写 `模块编码`，例如 `Test`。
3. 填写 `模块名称`，例如 `测试管理`。
4. `模块类型` 选择 `目录`。
5. `父模块` 保持为空。
6. `排序值` 填一个数字，例如 `10`。
7. 勾选 `启用`。
8. 点击 `保存`。

### 5.4 新建页面模块

1. 在左侧模块树选中父模块，例如 `测试管理`。
2. 点击 `新建子模块`。
3. 填写 `模块编码`，例如 `Test.Operation`。
4. 填写 `模块名称`，例如 `测试操作`。
5. `模块类型` 选择 `页面`。
6. `父模块` 会自动指向刚才选中的父模块。
7. `导航目标` 填 View 注册名称，例如 `OperationView`。
8. 填写 `排序值`，例如 `10`。
9. 勾选 `启用`。
10. 点击 `保存`。

### 5.5 新建操作模块

1. 在左侧模块树选中页面模块，例如 `用户管理`。
2. 点击 `新建子模块`。
3. 填写 `模块编码`，例如 `Security.Users.Delete`。
4. 填写 `模块名称`，例如 `删除用户`。
5. `模块类型` 选择 `操作`。
6. `导航目标` 留空。
7. 点击 `保存`。

操作模块一般对应按钮或命令，不对应菜单导航。

### 5.6 模块字段说明

| 字段 | 怎么填 |
| --- | --- |
| 模块 Id | 系统自动生成，不要手改 |
| 模块编码 | 稳定业务编码，建议用英文点分层，例如 `System.Settings` |
| 模块名称 | 给管理员看的中文名称 |
| 模块类型 | 目录、页面、操作 |
| 父模块 | 根模块为空，子模块选择父级 |
| 导航目标 | 页面模块填 Prism 导航名，操作模块留空 |
| 图标资源键 | 可选，对应 WPF 资源字典里的图标 Key |
| 排序值 | 同级排序用，数字越小越靠前 |
| 启用 | 不勾选时，该模块和全部子模块都不可访问 |
| 说明 | 可选，写清楚这个权限控制什么 |

### 5.7 模块配置注意事项

1. `Code` 不能重复，大小写也不要只靠大小写区分。
2. 已经在业务代码里使用的 `Code` 不要随便改，否则旧判断会失效。
3. `Action` 类型模块不能再有子模块。
4. 删除父模块前必须先删除所有子模块。
5. 停用父模块会导致所有子模块都不可访问，包括超级管理员也不能访问停用模块。

## 6. 角色权限操作流程

进入 `角色权限` 页签。

### 6.1 新建角色

1. 点击 `新建角色`。
2. 填写 `角色名称`，例如 `管理员`。
3. 填写 `说明`，例如 `系统维护和权限配置`。
4. 勾选 `启用`。
5. 点击 `保存角色资料`。

保存角色后，下面的模块权限表才会加载出来，`保存模块权限` 按钮才有意义。

### 6.2 给角色分配权限

1. 在左侧选择一个角色。
2. 在右侧模块权限树中展开目录节点，找到目标模块。比如 `Test` 是 Expander header，`Test.Operation` 会显示在它下面。
3. 在 `角色权限` 列选择：
   - `未设置`：该角色不对这个模块表达意见。
   - `允许`：该角色允许访问这个模块。
   - `拒绝`：该角色拒绝访问这个模块。
4. 如果希望权限作用到全部子模块，勾选 `包含后代`。
5. 点击 `保存模块权限`。

### 6.3 推荐角色示例

管理员：

| 模块 | 角色权限 | 包含后代 |
| --- | --- | --- |
| `Test` | 允许 | 是 |
| `System` | 允许 | 是 |
| `Security` | 允许 | 是 |

操作员：

| 模块 | 角色权限 | 包含后代 |
| --- | --- | --- |
| `Test.Operation` | 允许 | 否 |
| `Test.Parameters` | 允许 | 否 |

系统维护员：

| 模块 | 角色权限 | 包含后代 |
| --- | --- | --- |
| `System` | 允许 | 是 |
| `Security.Users.Delete` | 拒绝 | 否 |

### 6.4 角色注意事项

1. 停用角色后，该角色的全部权限规则都不参与计算。
2. 一个用户可以拥有多个角色。
3. 如果多个角色同时命中同一个模块，任意一个 `拒绝` 都会优先生效。

## 7. 用户角色操作流程

进入 `用户角色` 页签。

### 7.1 新建用户

1. 点击 `新建用户`。
2. `用户 Id` 自动生成。
3. 填写 `登录名`，例如 `admin`。
4. 填写 `显示名称`，例如 `系统管理员`。
5. 勾选 `启用`。
6. 如果这是第一个管理员，勾选 `超级管理员`。
7. 点击 `保存用户资料`。

权限库不保存密码。真正的用户名、密码、工号、刷卡信息等仍由登录系统负责。

### 7.2 关联角色

1. 在左侧选择一个用户。
2. 在 `关联角色` 穿梭框左侧选择角色，例如 `管理员` 或 `操作员`。
3. 使用中间按钮把角色移动到右侧，右侧列表就是当前用户将要关联的角色。
4. 点击 `保存用户角色`。

注意：`保存用户资料` 只保存登录名、显示名称、启用状态、超级管理员状态；角色勾选要点击 `保存用户角色`。

### 7.3 用户为什么不能直接设置模块权限

当前模型是纯角色授权：用户只关联角色，模块权限只配置在角色上。这样权限来源更清楚，也便于审计和复用。

如果某个用户需要例外权限，不要在用户上直接设置模块，而是新增一个角色来表达这个例外。例如：

| 例外需求 | 推荐做法 |
| --- | --- |
| 某个操作员不能删除用户 | 建 `禁止删除用户` 角色，对 `Security.Users.Delete` 配置拒绝，再关联给该用户 |
| 某个用户临时能看报表 | 建 `临时报表查看` 角色，对 `Reports` 配置允许，再关联给该用户 |

普通用户默认没有权限。只要没有从角色命中允许规则，就是拒绝。只要任一启用角色命中拒绝规则，也是拒绝。

## 8. 权限判定规则

业务代码调用：

```csharp
permissionService.HasPermission(currentUserId, "System.Settings")
```

内部规则顺序如下：

1. 用户不存在：拒绝。
2. 用户已停用：拒绝。
3. 模块不存在：拒绝。
4. 模块或任意父模块已停用：拒绝。
5. 用户是超级管理员：允许访问所有启用模块。
6. 读取用户关联的启用角色规则。
7. 查找目标模块自身规则，以及设置了 `包含后代` 的父级规则。
8. 命中任意 `拒绝`：拒绝。
9. 没有拒绝且命中至少一个 `允许`：允许。
10. 没有允许规则：拒绝。

核心原则就是：默认拒绝，拒绝优先，超级管理员也不能访问停用模块。

## 9. 和当前菜单对接

当前菜单配置在 `ViewModule/Settings/menus.json`，每个菜单已经有 `code` 字段，但现在是空字符串。

需要把它填成模块配置里的 `Code`：

```json
[
  {
    "code": "Test.Operation",
    "title": "测试操作",
    "image": "Operation",
    "checkImage": "CheckOperation",
    "viewName": "OperationView"
  },
  {
    "code": "Test.Parameters",
    "title": "测试参数",
    "image": "Params",
    "checkImage": "CheckParams",
    "viewName": "TestSettingView"
  },
  {
    "code": "System.Settings",
    "title": "系统配置",
    "image": "Setting",
    "checkImage": "CheckSetting",
    "viewName": "SystemSettingView"
  },
  {
    "code": "System.Calibration",
    "title": "系统校准",
    "image": "Calibration",
    "checkImage": "CheckCalibration",
    "viewName": "CalibrationView"
  },
  {
    "code": "Security.Users",
    "title": "用户管理",
    "image": "Users",
    "checkImage": "CheckUsers",
    "viewName": "UserManageView"
  }
]
```

然后在首页加载菜单时按权限过滤。当前 `HomePageViewModel` 还没有接当前登录用户 Id，下面是接入方向：

```csharp
var visibleMenus = menus
   .Where(menu =>
      !string.IsNullOrWhiteSpace(menu.Code) &&
      permissionService.HasPermission(currentUserId, menu.Code))
   .ToList();
```

导航时也要再判断一次：

```csharp
if (string.IsNullOrWhiteSpace(menu.Code) ||
    !permissionService.HasPermission(currentUserId, menu.Code))
{
   return;
}

manager.RequestNavigate(RegionConstant.MainRegion, menu.ViewName);
```

菜单隐藏只是体验层保护，真正执行导航时还要判断，防止绕过界面直接触发命令。

## 10. 保护页面里的按钮和业务操作

页面上的敏感按钮建议用 `Action` 模块控制。

例如删除用户：

1. 在模块配置中创建 `Security.Users.Delete`。
2. 在角色权限里配置允许或拒绝。
3. 在删除命令执行前判断：

```csharp
if (!permissionService.HasPermission(currentUserId, "Security.Users.Delete"))
{
   return;
}

DeleteUser(userId);
```

建议把常用操作编码集中放到一个常量类，避免散落在多个 ViewModel 中：

```csharp
public static class ModuleCodes
{
   public const string UserManagement = "Security.Users";
   public const string DeleteUser = "Security.Users.Delete";
}
```

## 11. 第一个管理员怎么来

空数据库里没有用户。如果系统一开始就要求权限判断，那么没人能进入权限配置页。

首次部署时需要一个初始化管理员。推荐在应用启动或安装流程中做一次：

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

这里的 `bootstrapUserId` 必须和登录系统返回给业务代码的用户 Id 一致。

当前 `LoginViewModel` 还没有真实登录逻辑，所以后续正式接入时至少要补齐：

1. 登录成功后得到当前用户 Id。
2. 把当前用户 Id 存到应用会话服务中，例如 `ICurrentUserContext`。
3. 首页菜单加载和按钮命令都从会话服务读取当前用户 Id。
4. 登录用户如果不存在权限库，可以同步创建普通用户，或要求管理员预先创建。

## 12. 数据库文件和生命周期

当前 `PSS_BAR_WPF/App.xaml.cs` 中会创建：

```csharp
var options = new LiteDbPermissionOptions(path);
var store = new LiteDbPermissionStore(options);
var service = new StoredPermissionService(store);
containerRegistry.RegisterSingleton<IPermissionStore>(() => store);
containerRegistry.RegisterSingleton<IPermissionService>(() => service);
```

权限数据存在 LiteDB 单文件数据库中，当前文件名是 `data.db`。如果希望数据库固定放到程序输出目录，建议把路径整理成：

```csharp
var path = Path.Combine(AppContext.BaseDirectory, "data.db");
```

应用退出时仓储和服务应释放。如果使用 Prism 容器统一管理单例，通常由容器处理；如果手动创建，退出时执行：

```csharp
service.Dispose();
store.Dispose();
```

## 13. 非 Prism 场景打开权限界面

当前主程序是 Prism，所以 `PermissionManagementView` 可以从 Prism 容器解析 `IPermissionStore`。

如果你在独立测试窗口、临时工具或非 Prism 宿主中打开它，需要先配置仓储：

```csharp
var options = new LiteDbPermissionOptions(databasePath);
var store = new LiteDbPermissionStore(options);

PermissionControlRuntime.ConfigureStore(store);
var view = new PermissionManagementView();
```

不再需要时清除：

```csharp
PermissionControlRuntime.ClearConfiguredStore();
store.Dispose();
```

## 14. 常见问题

### 14.1 配了权限但菜单还没变化

当前项目还没有在 `HomePageViewModel.LoadedAsync` 中按 `IPermissionService` 过滤菜单。需要先给 `menus.json` 填 `code`，再接入当前用户 Id 和菜单过滤逻辑。

### 14.2 用户能看到父级目录，但不能点击父级目录

这是正常的。`GetVisibleModuleTree` 会保留父级目录用于展示树结构，但父节点的 `CanAccess` 可能是 `false`。导航前必须检查 `CanAccess`。

### 14.3 为什么超级管理员也进不了某个模块

检查模块或父模块是否停用。超级管理员可以绕过普通权限规则，但不能访问停用模块。

### 14.4 为什么角色允许了，用户还是被拒绝

检查该用户关联的其他角色里是否有 `拒绝`。系统规则是拒绝优先。

### 14.5 为什么点击保存用户后角色没有保存

`保存用户资料` 只保存用户基本资料。角色关联要点击 `保存用户角色`。

### 14.6 为什么操作模块不能勾选包含后代

`Action` 是叶子节点，不允许有子模块，因此不支持 `包含后代`。

### 14.7 删除模块失败

如果模块下面还有子模块，系统会拒绝删除。需要从最末级子模块开始删。

## 15. 实施检查清单

上线前建议逐项检查：

1. `PermissionControl` 已被主程序和需要鉴权的模块引用。
2. 应用启动时已注册 `IPermissionStore` 和 `IPermissionService`。
3. 数据库路径已确认，不会因为工作目录变化写到意外位置。
4. 已有一个可用的超级管理员。
5. `menus.json` 的 `code` 已填写，并与模块配置中的 `Code` 一致。
6. 登录后可以拿到稳定的当前用户 Id。
7. 首页菜单加载时已经按权限过滤。
8. 导航前已经再次调用 `HasPermission`。
9. 敏感按钮和业务命令已经使用 `Action` 模块鉴权。
10. 普通用户测试过默认拒绝、角色允许、角色拒绝、停用模块四种情况。

## 16. 主要代码入口

| 文件 | 作用 |
| --- | --- |
| `PermissionControl/Views/PermissionManagementView.xaml` | 权限配置界面 |
| `PermissionControl/ViewModels/ModuleManagementViewModel.cs` | 模块配置逻辑 |
| `PermissionControl/ViewModels/UserPermissionManagementViewModel.cs` | 用户资料和角色关联 |
| `PermissionControl/ViewModels/RolePermissionManagementViewModel.cs` | 角色和角色权限 |
| `PermissionControl/Persistence/LiteDbPermissionStore.cs` | LiteDB 持久化 |
| `PermissionControl/PermissionService.cs` | 权限判定算法 |
| `PermissionControl/StoredPermissionService.cs` | 数据变化后自动刷新权限快照 |
| `PermissionControl/PermissionControlRuntime.cs` | 非 Prism 场景手动配置仓储 |
| `PSS_BAR_WPF/App.xaml.cs` | 当前主程序注册权限服务的位置 |
| `ViewModule/ViewModels/HomePageViewModel.cs` | 当前首页菜单加载和权限配置入口 |
| `ViewModule/Settings/menus.json` | 当前菜单配置文件 |
