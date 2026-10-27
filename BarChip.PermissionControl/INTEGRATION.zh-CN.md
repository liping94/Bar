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
- 模块内至少一个页签可用时保留父菜单；工位参数与公共参数分别汇总各自的子页签。曲线坐标属于工位参数，排在参数分档规格之后、流程配置之前；保留 `Test.Parameters.Curves` 权限编码，已有授权继续生效。
- 撤回当前页面权限后自动选择剩余可用项；全部撤回时清空内容并显示无可用功能提示。
- Prism 导航在创建或复用页面之前检查权限，直接跳转和历史导航不能绕过菜单限制。
- 用户或角色停用立即生效；多个角色合并时明确拒绝优先；未登录、用户不存在、未知权限、无授权均拒绝。

权限维度是功能页签。例如「测试条件」适用于所有工位，不区分具体工位实例，也不拆分同页内的查看与编辑权限。已经开始的设备任务遵循原有的停止和取消流程，权限变更不会强制终止设备线程。

## 维护入口

| 文件 | 用途 |
| --- | --- |
| `ApplicationPermissions.cs` | 唯一模块及页签目录，包含编码、显示名称和实际导航目标 |
| `PermissionSession.cs` | 当前账号权限快照，监听登录账号和仓储变化 |
| `PermissionGate.cs` | WPF 附加属性，控制可见性、禁用状态及页签回退 |
| `ViewModels/UsersRolesViewModel.cs` | 用户、角色编辑，事务保存及实际权限预览 |
| `../BarChip.View/Services/PermissionNavigationLoader.cs` | Prism 导航拦截 |
| `../BarChip.App/App.xaml.cs` | 启动时注册目录、仓储、会话和导航拦截器 |

新增功能时，同时加入目录、导航注册、界面门控以及执行入口的权限检查：

```xml
<Button security:PermissionGate.Code="Test.Parameters.Flow" ... />
```

```csharp
PermissionSession.Current.Demand("Test.Parameters.Flow");
```

异步确认弹窗结束后、开始实际写入前，应再次判断权限。统一保存草稿也须验证对应页面权限。

注册目录不会覆盖已有模块主键、停用状态或外部规则。首次引入某模块的子页签时，将旧版对整个页面的精确授权展开为当时的页签授权；新界面保存叶子级规则，后续新增页签不会自动授权。已有显式继承规则仍按原语义生效，继承拒绝不能由页面勾选覆盖。

## 验证

`BarChip.View.Tests/PermissionIntegrationTests.cs` 覆盖默认拒绝、目录迁移、事务回滚、多角色拒绝优先、真实 WPF 编辑、页签隐藏、账号切换、撤权回退、直接导航以及关键操作入口。测试使用临时或内存数据库，不修改正式账号数据。

```powershell
dotnet build BarChip.View.Tests/BarChip.View.Tests.csproj --artifacts-path artifacts/permission-validation
dotnet artifacts/permission-validation/bin/BarChip.View.Tests/debug/BarChip.View.Tests.dll --filter TestPermission
```

HTML 原型仍在 `design/users-and-roles.html`，仅用于交互演示，浏览器数据不连接真实账号数据库。
