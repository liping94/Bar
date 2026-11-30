# 用户与角色：项目实际接入

实际入口为主界面的「用户与角色」，使用项目共享样式，随深浅主题切换。页面只保留「用户」「角色」两个页签，模块编码与导航配置由代码维护。

## 使用流程

1. 使用有管理权限的账号登录，打开「用户与角色」。
2. 在「角色」中新增角色，展开模块，勾选具体功能页签。模块复选框支持批量选择，半选表示仅部分页签已授权；未开放功能不可勾选。
3. 保存角色后，在「用户」中创建账号、设置初始密码并分配一个或多个角色。已有用户的密码留空表示保持原密码。
4. 用户详情下方会显示角色合并后的实际可用功能。保存后立即生效，切换账号无需重启。

用户资料和角色关联一次保存；角色资料和授权规则一次保存，失败时事务回滚。正在使用的角色需要先解除用户关联才能删除。超级管理员不可删除、停用或降级，保留恢复入口。

## 页面行为

- 未授权的主菜单、页签和对应入口隐藏，相关执行与保存命令拒绝操作。
- 模块内至少一个入口可用时保留父菜单。「计划配置」使用 `Test.PlanConfiguration`，下设启动预检（`Test.Parameters.Preflight`）和 CSV 模板（`Test.Parameters.TemplateCsv`）。两个子项沿用原有的直接授权，继承授权从新父级计算。「测试参数」汇总各工位参数页签，曲线坐标使用 `Test.Parameters.Curves`。
- 撤回当前页面权限后自动选择剩余可用项；全部撤回时清空内容并显示无可用功能提示。
- Prism 导航在创建或复用页面之前检查权限，直接跳转和历史导航不能绕过菜单限制。
- 用户或角色停用立即生效；多个角色合并时明确拒绝优先；未登录、用户不存在、未知权限、无授权均拒绝。

权限维度是功能页签。例如「测试条件」适用于所有工位，不区分具体工位实例，也不拆分同页内的查看与编辑权限。已经开始的设备任务遵循原有的停止和取消流程，权限变更不会强制终止设备线程。

`PermissionGate` 在 WPF 设计模式下跳过权限样式和会话订阅，使未登录的设计器也能预览页面。检查放在附加属性设置与控件加载两个入口，兼顾控件加入设计树后才继承设计模式标记的情况。运行时仍由 `PermissionSession` 按真实账号判定，未登录时继续隐藏。维护页面时保留 `PermissionGate.Code`，不要为了预览而移除权限控制。

## 维护入口

| 文件 | 用途 |
| --- | --- |
| `ApplicationPermissions.cs` | 唯一模块及页签目录，包含编码、显示名称和实际导航目标 |
| `PermissionSession.cs` | 当前账号权限快照，监听登录账号和仓储变化 |
| `PermissionGate.cs` | WPF 附加属性，控制可见性、禁用状态及页签回退 |
| `ViewModels/UsersRolesViewModel.cs` | 用户、角色编辑，事务保存及实际权限预览 |
| `../BarChip.View/Services/Navigation/PermissionNavigationLoader.cs` | Prism 导航拦截 |
| `../BarChip.App/App.xaml.cs` | 启动时注册目录、仓储、会话和导航拦截器 |

## 新增页面、页签或功能单元

与现有页面一起授权的面板、按钮或子控件，沿用该页面的叶子权限编码。管理员需要单独授权的功能，才在 `ApplicationPermissions.Groups` 中增加 `Page`。使用稳定且唯一的 `Code`，显示名称从中英文语言资源读取。已有功能换位置时保留原编码，继承关系由目录父级决定。[权限目录](ApplicationPermissions.cs)

### 新增主菜单页面

1. 在权限目录登记 `Group` 和它的叶子项。像「日志查询」这种整页一起授权的入口，可以让 `Group` 和唯一的 `Page` 共用同一个编码及 View 名。带多个独立授权页签的入口由父级汇总子项权限。
2. 在 `menus.json` 增加主菜单，填写 `code`、本地化 `title`、图标及 `viewName`。首页按 `CanNavigate(viewName)` 筛选菜单，所以 `viewName` 要和权限目录中的 `View` 及 Prism 注册名一致。[主菜单配置](../BarChip.View/Settings/menus.json)
3. 在对应 Prism 模块中调用 `RegisterForNavigation`，并让导航入口在请求前加载该模块。普通主页面参考 `MainNavigationModule`。单独的按需模块可参考「日志查询」的 `Diagnostics.LogQuery`、`LogQueryView` 和 `LogQueryModule`。在页面根元素及相关操作命令上使用该叶子编码。[导航模块](../BarChip.View/Profiles/NavigationModules.cs) · [日志查询模块](../BarChip.View/Profiles/LogQueryModule.cs) · [首页导航](../BarChip.View/ViewModels/HomePageViewModel.cs) · [日志查询视图](../BarChip.View/Views/LogQueryView.xaml)

### 在现有页面中新增可导航页签

1. 在所属 `Group.Pages` 中登记新 `Page`，填上叶子编码、显示名称及 View 名。在所属 Prism 模块注册该 View。这类页签由父页面显示，首页 `menus.json` 只登记父页面。
2. 使用同一个叶子编码保护页签入口和子视图根元素。静态页签把 `PermissionGate.Code` 设在对应的页签按钮上，绑定父 ViewModel 的导航命令。由 ViewModel 生成的页签列表按 `CanAccess(page.Code)` 筛选，例如工位参数的 `ConditionBaseViewModel.RefreshPages`。[工位参数 ViewModel](../BarChip.View/ViewModels/ConditionBaseViewModel.cs)
3. 在父 ViewModel 中用 `CanNavigate(viewName)` 检查目标，再发起区域导航。接入现有的默认页与撤权回退逻辑。使用静态目标列表的页面还需要把新 View 加入该列表和默认选择逻辑，例如「计划配置」的 `Navigate` 与 `RefreshNavigation`。当前子页被撤权时，父 ViewModel 停用该区域的旧视图并清理导航历史，再切换到仍可访问的页签。

「计划配置 → 启动预检」是完整示例。页签按钮和 `ProductionPreflightView` 使用 `ApplicationPermissions.ProductionPreflight`（`Test.Parameters.Preflight`）。该叶子归属 `Test.PlanConfiguration`，只给角色授予它时，用户可打开「计划配置」并进入「启动预检」，「CSV 模板」保持隐藏。[计划配置视图](../BarChip.View/Views/PlanConfigurationView.xaml) · [计划配置 ViewModel](../BarChip.View/ViewModels/PlanConfigurationViewModel.cs)

### 在同一视图中新增页签、面板或按钮

1. 要独立授权时，在所属 `Group.Pages` 中登记叶子 `Page`。内容直接嵌入现有 View 时，省略 `Page.View` 即可。普通界面单元沿用已有叶子编码。现有权限按功能划分，新增一台工位实例继续使用同一组工位页签权限。
2. 在具体的 `TabItem`、面板或按钮上设置 `PermissionGate.Code`。例如生产操作中的「测试记录」使用 `security:PermissionGate.Code="Test.Operation.Results"`。静态 `TabItem` 由 `PermissionGate` 调整失权后的选中项。若父 ViewModel 还维护 `SelectedIndex`、权限列表或选中分支，要同步维护，例如生产操作的 `DockTab` 和 `DetailTab`。[生产操作视图](../BarChip.View/Views/OperationView.xaml) · [生产操作 ViewModel](../BarChip.View/ViewModels/OperationViewModel.cs)

### 检查命令与授予权限

1. 保存、执行、导出等受控命令在 ViewModel 的 `CanExecute` 中用 `PermissionSession.Current.CanAccess` 检查叶子编码，在权限会话变化时刷新命令状态。在实际执行入口用 `Demand` 或等效检查验证同一编码。父菜单的聚合编码只表示有任一子项可访问。快捷键、统一保存草稿等入口也应走相同的叶子鉴权。异步确认、排队或校验结束后，在开始实际写入或执行前再次检查。例如 `ProductionPreflightViewModel.SavePendingAsync` 在等待保存锁后以及校验通过、写入前均调用 `Demand(PermissionCode)`。[启动预检 ViewModel](../BarChip.View/ViewModels/ProductionPreflightViewModel.cs)
2. 应用启动时登记新增项，随后在「用户与角色 → 角色」中勾选该功能，保存并分配角色。父级复选框批量处理当前叶子；已有角色通常需要补勾新增项，已有可向下继承的规则仍按当前目录生效。普通账号无有效允许时默认拒绝，明确拒绝优先。用普通账号验证，只授予一个子项时应能打开父菜单和该子项。

`Page.Available` 控制应用是否开放该叶子。已有模块登记时会保留 LiteDB 中的停用状态。把已有占位项改为开放时，要核对当前权限库中的模块是否启用；例如「数据存储」「工厂模式」最初以 `Available: false` 登记。

## 具体代码实现

以下片段摘取当前实现中的权限相关部分，省略的业务代码仍以链接中的完整源码为准。阅读顺序从启动注册，到界面导航，再到保存和撤权刷新。

### 启动时注册目录、会话和导航拦截器

`App.RegisterTypes` 创建权限仓储后执行以下注册。新增 `Page` 随应用启动写入权限库，角色编辑界面随后从目录生成授权选项。

```csharp
ApplicationPermissions.Register(store);
PermissionSession.Current.Configure(store);
containerRegistry.Register<Prism.Regions.IRegionNavigationContentLoader, PermissionNavigationLoader>();
```

`Register` 用 `builtin:` 加编码作为内置模块 ID，将 `Group` 登记为父节点，将 `Group.Pages` 中编码不同的项登记为子节点。像「日志查询」这种同编码分组和叶子共用一条模块记录。首次登记子节点时将 `Page.View` 写入 `NavigationTarget`。已有内置子节点调整分组时更新 `ParentId`、名称和排序，原有授权继续引用同一 ID。当前业务导航的 View 与权限编码映射由 `ApplicationPermissions.ForView` 查询代码目录。[应用注册](../BarChip.App/App.xaml.cs) · [目录登记](ApplicationPermissions.cs)

### 目录如何对应实际页面

「计划配置」当前使用以下分组。`PlanConfiguration` 是父入口编码，两个 `Page` 是管理员可分别勾选的叶子。

```csharp
new Group(
    PlanConfiguration,
    BarChip.Language.LangService.Instance.GetValue("HpPlanConfiguration"),
    "PlanConfigurationView",
    new[]
    {
        new Page(
            ProductionPreflight,
            BarChip.Language.LangService.Instance.GetValue("TsvMenuPreflight"),
            "ProductionPreflightView"),
        new Page(
            TemplateCsv,
            BarChip.Language.LangService.Instance.GetValue("CsvTemplateTitle"),
            "CsvTemplateDesignerView")
    })
```

这里的常量分别是 `Test.PlanConfiguration`、`Test.Parameters.Preflight` 和 `Test.Parameters.TemplateCsv`。`ForView("ProductionPreflightView")` 返回 `ProductionPreflight`，`ForView("PlanConfigurationView")` 返回 `PlanConfiguration`。父子关系取自 `Groups` 以及持久化的 `ParentId`，所以这两个子项都归入「计划配置」。[权限目录](ApplicationPermissions.cs)

`ConditionBaseView` 和 `StationConfigurationView` 在 `ForView` 中有专门映射，`Leaves` 再将它们展开为工位参数的叶子集合。新增复用其他分组叶子的入口时，可以参考这两个方法里的映射。[权限目录](ApplicationPermissions.cs)

### CanAccess、CanNavigate 和 Demand 如何判定

`PermissionSession.CanAccess` 的当前实现先取得登录账号和快照，再计算该编码包含的叶子。

```csharp
public bool CanAccess(string? code)
{
    var id = AccountInfo.Instance.User?.Id;
    var snapshot = _snapshot;
    if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(code) || snapshot is null) return false;
    var pages = ApplicationPermissions.Leaves(code).ToArray();
    return pages.Length > 0
        ? pages.Any(p => p.Available && snapshot.HasPermission(id, p.Code))
        : snapshot.HasPermission(id, code);
}

public bool CanNavigate(string view) =>
    ApplicationPermissions.ForView(view) is { } code && CanAccess(code);
```

传入父分组时，`Any` 表示至少一个已开放的叶子可访问。传入具体叶子时，只判断该功能。`CanNavigate` 先把 View 名解析成编码，未登记的 View 得到 `false`。`Demand` 调用同一个 `CanAccess`，失败时抛出本地化的 `UnauthorizedAccessException`。[权限会话](PermissionSession.cs)

快照中的 `PermissionService.Authorize` 依次检查账号和模块是否存在、账号是否启用、模块及祖先是否启用。通过这些检查的超级管理员获准访问。普通账号合并启用角色的规则，有明确拒绝就拒绝，有允许才放行。继承规则根据 `AppliesToDescendants` 沿模块父链查找。[权限计算](PermissionService.cs)

### 主菜单和 Prism 导航在哪里检查

`HomePageViewModel.RefreshAuthorizedMenus` 从完整菜单中过滤目标 View，保留当前有权访问的入口。

```csharp
var allowed = _allMenus
    .Where(m => m.ViewName is not null && PermissionSession.Current.CanNavigate(m.ViewName))
    .ToList();
MenuInfos!.Clear();
MenuInfos.AddRange(allowed);
```

因此新增菜单时，应同时登记权限目录中的 View 和 Prism 导航目标。首页 `NavigateMainRegion` 在导航前再次调用 `CanNavigate(menu.ViewName)`，随后加载对应按需模块并请求导航。[首页 ViewModel](../BarChip.View/ViewModels/HomePageViewModel.cs) · [菜单配置](../BarChip.View/Settings/menus.json)

Prism 最终加载或复用页面时经过 `PermissionNavigationLoader.LoadContent`。当前完整方法如下。

```csharp
public object LoadContent(IRegion region, NavigationContext context)
{
    var target = Uri.UnescapeDataString(context.Uri.OriginalString.Split('?')[0].TrimStart('/'));
    if (!PermissionSession.Current.CanNavigate(target))
        throw new UnauthorizedAccessException(Language.LangService.Instance.GetValue("UiYourAccountCannotOpenThisPage"));
    return _inner.LoadContent(region, context);
}
```

这里从导航 URI 提取 View 名，先检查权限，再交给 Prism 获取内容。直接调用区域导航和通过历史记录加载页面都会执行该检查。[导航拦截器](../BarChip.View/Services/Navigation/PermissionNavigationLoader.cs)

### 页签入口和子视图如何绑定权限

「启动预检」的入口定义在 `PlanConfigurationView.xaml`。点击后执行父 ViewModel 的 `NavigateCommand`，参数是实际注册的 View 名。

```xml
<RadioButton
    Content="{DynamicResource TsvMenuPreflight}"
    Style="{StaticResource SettingsTab}"
    IsChecked="{Binding CurrentView,Converter={StaticResource SelectedView},ConverterParameter=ProductionPreflightView,Mode=OneWay}"
    Command="{Binding NavigateCommand}"
    CommandParameter="ProductionPreflightView"
    security:PermissionGate.Code="{x:Static security:ApplicationPermissions.ProductionPreflight}" />
```

父视图声明 `xmlns:security="clr-namespace:BarChip.PermissionControl;assembly=BarChip.PermissionControl"`。子视图 `ProductionPreflightView` 的根 `UserControl` 也设置同一个 `PermissionGate.Code`，并保留对应的 `d:DataContext`。[父视图](../BarChip.View/Views/PlanConfigurationView.xaml) · [子视图](../BarChip.View/Views/ProductionPreflightView.xaml)

`PermissionGate` 注册附加属性 `Code`。属性变化时进入 `Attach`，控件加载时进入 `Loaded`，随后安装权限样式并调用 `Update`。核心处理如下。

```csharp
var denied = new Trigger { Property = AllowedProperty, Value = false };
denied.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed));
denied.Setters.Add(new Setter(UIElement.IsEnabledProperty, false));

// Update 根据当前会话设置该控件的权限状态。
element.SetValue(AllowedProperty, PermissionSession.Current.CanAccess(GetCode(element)));
```

该触发器加入基于控件原样式的新样式。已有普通 `Visibility` Binding 会合并为 `MultiBinding`，同时满足业务可见性和权限才显示。控件加载期间使用弱事件监听 `PermissionSession.Changed`，卸载时释放订阅。处理静态 `TabItem` 时，还会在 Dispatcher 中把不可用的选中项调整到首个可见且启用的页签。业务导航和保存命令继续由 ViewModel 负责。[附加属性实现](PermissionGate.cs)

### 父 ViewModel 如何导航和撤权回退

`MainNavigationModule` 登记了子视图及其 ViewModel。

```csharp
containerRegistry.RegisterForNavigation<ProductionPreflightView, ViewModels.ProductionPreflightViewModel>();
```

`PlanConfigurationViewModel.Navigate` 由 `[RelayCommand]` 生成 `NavigateCommand`。它检查 View 名是否属于允许的目标集合、页面和参数是否加载完成、区域是否存在，并通过 `CanNavigate(viewName)` 鉴权。导航到预检页前加载 `FlowRuntimeModule`，导航成功后才更新 `CurrentView`。页签的 `IsChecked` 随该属性刷新。[导航注册](../BarChip.View/Profiles/NavigationModules.cs) · [父 ViewModel](../BarChip.View/ViewModels/PlanConfigurationViewModel.cs)

父 ViewModel 订阅权限变化后调用 `RefreshNavigation`，当前完整方法如下。

```csharp
private void RefreshNavigation()
{
    if (!_loaded || !_context.ParametersLoaded || !_manager.Regions.ContainsRegionWithName(RegionConstant.PlanConfigurationRegion))
        return;
    var access = PermissionSession.Current;
    if (CurrentView is { } selected && access.CanNavigate(selected)) return;

    var region = _manager.Regions[RegionConstant.PlanConfigurationRegion];
    foreach (var view in region.ActiveViews.ToArray()) region.Deactivate(view);
    region.NavigationService.Journal.Clear();
    CurrentView = null;
    if (access.CanNavigate(nameof(ProductionPreflightView))) Navigate(nameof(ProductionPreflightView));
    else if (access.CanNavigate(nameof(CsvTemplateDesignerView))) Navigate(nameof(CsvTemplateDesignerView));
}
```

新增第三个可导航页签时，需在 `Navigate` 的目标集合和 `RefreshNavigation` 的候选项中加入新 View。动态生成工位参数页签的 `ConditionBaseViewModel.RefreshPages` 则直接枚举权限目录，用 `CanAccess(p.Code)` 过滤后重建 `Items`，优先保留仍获准的当前页。[父 ViewModel](../BarChip.View/ViewModels/PlanConfigurationViewModel.cs) · [动态工位页签](../BarChip.View/ViewModels/ConditionBaseViewModel.cs)

### 同一视图中的 TabItem 如何控制

生产操作的「测试记录」直接嵌入 `OperationView`，对应目录项省略 View 名。界面中的权限属性如下，注释处代表该页签已有内容。

```xml
<TabItem
    security:PermissionGate.Code="Test.Operation.Results"
    Header="{DynamicResource UiTestRecords}">
    <!-- 该页签已有的测试记录内容 -->
</TabItem>
```

该 `TabControl.SelectedIndex` 绑定 `DockTab`。ViewModel 的属性设置器使用 `AuthorizedTab(value, ["Results", "Logs", "Magazine"])` 校正索引。`AuthorizedTab` 检查指定索引的权限，失效时返回第一个有权访问的索引，全部失效时为 `-1`。`OnPermissionChanged` 重新赋值 `DockTab`、`DetailTab`，触发索引校正并刷新图表与命令。新增静态页签时要让 XAML 顺序和该数组顺序一致。[生产操作视图](../BarChip.View/Views/OperationView.xaml) · [生产操作 ViewModel](../BarChip.View/ViewModels/OperationViewModel.cs)

### 保存命令如何检查实际执行权限

「启动预检」继承流程编辑器。基类根据 `FlowActionScope.Preflight` 将 `PermissionCode` 取为 `ApplicationPermissions.ProductionPreflight`。`CanSave` 将页面状态与该叶子权限一起判断，并由 `[RelayCommand(CanExecute = nameof(CanSave))]` 关联到 `SaveAsync`。[流程编辑器基类](../BarChip.View/ViewModels/FlowConfigurationViewModel.cs) · [启动预检 ViewModel](../BarChip.View/ViewModels/ProductionPreflightViewModel.cs)

```csharp
private bool CanSave() =>
    HasConfiguration && HasUnsavedChanges && PermissionSession.Current.CanAccess(PermissionCode);
```

`SaveAsync` 调用 `SavePendingAsync`，捕获异常后通过 `HomePage` Token 显示提示。`SavePendingAsync` 的当前实现如下。

```csharp
public async Task SavePendingAsync()
{
    await _saveGate.WaitAsync();
    try
    {
        PermissionSession.Current.Demand(PermissionCode);
        if (Context.Condition is not { } owner || !HasUnsavedChanges) return;
        var revision = EditRevision;
        var snapshot = owner.PreflightFlow.Clone();
        var issues = await Task.Run(() => Services.Validator.Validate(snapshot, actionScope: FlowActionScope.Preflight)
            .Concat(ProductionPreflight.FindUnavailableActions(Services, snapshot)).ToArray());
        if (issues.Length > 0)
        {
            ReportValidationIssues(revision, issues);
            throw new InvalidOperationException(LangService.Instance.GetValue("UiPreflightSaveValidationFailed"));
        }

        // 校验和写入使用同一快照，校验期间发生的新修改仍保留为草稿。
        PermissionSession.Current.Demand(PermissionCode);
        await Context.SavePreflightAsync(owner, snapshot);
    }
    finally { _saveGate.Release(); }
}
```

第一次 `Demand` 放在等待 ViewModel 保存锁之后，第二次放在异步校验之后，检查校验期间发生的账号切换或撤权。随后 `AppContext.SavePreflightAsync` 等待条件保存锁，验证当前计划并提交快照。统一草稿保存也通过 `IModelDraft.SavePendingAsync` 调用该方法。权限会话变化时，`AccessChanged` 调用 `SaveCommand.NotifyCanExecuteChanged()`，使按钮及时更新可用状态。[启动预检保存](../BarChip.View/ViewModels/ProductionPreflightViewModel.cs) · [统一草稿保存](../BarChip.View/Store/AppContext.cs)

### 角色勾选如何变成规则并刷新页面

`UsersRolesViewModel` 从 `ApplicationPermissions.Groups` 构造分组和叶子选项。保存角色时，勾选项生成 `PermissionEffect.Allow`。未勾选项如果已有明确拒绝，或存在继承允许，就生成 `PermissionEffect.Deny`，使取消勾选可以覆盖继承允许。随后调用 `SaveRoleWithPermissions`，把角色资料和规则放在同一事务提交。[用户与角色 ViewModel](ViewModels/UsersRolesViewModel.cs)

```text
保存角色与规则
  → LiteDbPermissionStore 提交事务，触发 DataChanged
  → PermissionSession.StoreChanged 重建 PermissionService 快照
  → PermissionSession.Notify 在 UI 线程发布 Changed
  → 首页刷新菜单，PermissionGate 刷新可见性
  → 父 ViewModel 调整当前页签，操作命令刷新 CanExecute
```

切换登录账号通过 `AccountInfo.Instance.PropertyChanged` 进入同一个会话通知流程。新增页面的 ViewModel 需要将会话变化接入已有的导航回退与命令刷新方法，采用项目现有的弱事件订阅，或在加载、卸载时成对订阅和解除订阅。[权限仓储](Persistence/LiteDbPermissionStore.cs) · [权限会话](PermissionSession.cs)

## 验证

- 使用普通账号检查未授权时菜单或页签隐藏，直接 Prism 导航被拒绝，快捷键与保存、启动等操作同样受控。
- 只授予一个叶子，检查父菜单可见、默认落在获准页签、同级未授权功能仍隐藏。
- 在当前页签撤权，检查能否切到其余可用项。撤回全部子项时检查是否退出该页面、清理旧内容。切换账号后再次检查。涉及权限规则修改时，再核对多角色拒绝优先与保存事务回滚。

```powershell
dotnet build BarChip.App/BarChip.App.csproj
```

HTML 原型仍在 `design/users-and-roles.html`，仅用于交互演示，浏览器数据不连接真实账号数据库。
