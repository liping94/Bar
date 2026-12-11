# BarChip / PSS BAR 唯一开发与类库编程手册

BarChip（界面名称 **PSS BAR**）是面向 Bar 芯片自动化测试的 Windows WPF 桌面软件。本手册是全仓库**唯一完整开发与类库编程指南**，覆盖系统架构、WPF 页面与主题、流程 Action/脚本、`FlowEngine` 独立编排、**`Instrument`（源表与数字万用表）独立与集成编程全参考**、**`Spectrometer`（光谱仪）独立与集成编程全参考**、开关与 TCP 通信、实时曲线导出、极简 `[DataField]` + `MeasurementRegistry`（分档/合格/CSV/路径模板）、以及生产追溯与 `BarChip.Data` 多数据库接入。

> 编码与协作规范请严格遵循 [AGENTS.md](AGENTS.md)；构建快速入口见 [README.md](README.md)。

---

## 总目录与按任务速查

| 你想查阅的内容 | 直达章节 |
| --- | --- |
| 19 个项目结构、构建运行、界面到源码入口、本地存储与完整主题配色 | [第一章 项目概览、构建、目录地图与主题颜色](#第一章-项目概览构建目录地图与主题颜色) |
| 应用启动、测试计划 `.plan.json`、6 层参数表、新增条件字段与权限页面教程 | [第二章 应用启动、配置模型与 WPF 页面开发](#第二章-应用启动配置模型与-wpf-页面开发) |
| 编写工位/预检 Action、定电流 Vf 完整类、C# 脚本、跨工位信号、独立使用 `FlowEngine` | [第三章 Action、流程编排、C# 脚本与 FlowEngine](#第三章-action流程编排c-脚本与-flowengine) |
| 在 BarChip 内注入 `IStationHardware`、防死锁租约、多设备联调、开关驱动与 `TcpCommunication` | [第四章 BarChip 硬件租约、多设备协同、开关与 TCP 通信](#第四章-barchip-硬件租约多设备协同开关与-tcp-通信) |
| **独立或集成调用源表 & DMM（含连接配置、全部接口/枚举/扩展、9 大完整案例与 FAQ）** | [第五章 Instrument 源表与数字万用表完整编程手册](#第五章-instrument-源表与数字万用表完整编程手册) |
| **独立或集成调用光谱仪（含 AQ6370/MS9740/CY6362D/AE8600 能力、全 API、8 大完整案例与 FAQ）** | [第六章 Spectrometer 光谱仪完整编程手册](#第六章-spectrometer-光谱仪完整编程手册) |
| 提交整批/流式/多轴曲线、实时渲染链路、Action 外诊断图与离屏保存图片 | [第七章 曲线图表接入、实时渲染与图片导出](#第七章-曲线图表接入实时渲染与图片导出) |
| `[DataField]`、`MeasurementRegistry` 新增测量集合、合格/分档、`FileOperation.Csv` 与路径模板 | [第八章 可选字段、测量集合、分档合格、CSV 与路径模板](#第八章-可选字段测量集合分档合格csv-与路径模板) |
| 生产预检与物料调度、`BarChip.Data` 四数据库完整读写示例、轮次查询 SQL 与运行排查 | [第九章 生产运行、BarChip.Data 多数据库与运行排查](#第九章-生产运行barchipdata-多数据库与运行排查) |

---

## 第一章 项目概览、构建、目录地图与主题颜色

### 1.1 技术栈与构建验证

- **目标框架**：应用及 UI 为 `net6.0-windows`（Windows x64），`FlowEngine`、`TcpCommunication` 为 `netstandard2.0`，其余基础类库为 `net6.0`。
- **工具链约定**：SDK 固定于 [global.json](global.json)（`.NET SDK 9.0.317`，兼容 VS 2022 17.14，不更改目标运行时），语言与包版本集中于 [Directory.Build.props](Directory.Build.props) 与 [Directory.Packages.props](Directory.Packages.props)。
- **核心三方库**：Prism / DryIoc `8.1.97`、CommunityToolkit.Mvvm `8.4.2`、HandyControl `3.5.1`、ScottPlot.WPF `5.0.55`、Nodify `7.3.0`、WebView2 + Monaco + Roslyn Scripting `4.11.0`、Newtonsoft.Json、SqlSugar `5.1.4.221`、LiteDB `5.0.21`、Serilog、NI VISA / CsWin32。

```powershell
dotnet --version
dotnet restore .\BarChip.sln
dotnet build .\BarChip.sln --no-restore
dotnet run --project .\BarChip.App\BarChip.App.csproj --no-build

# VS 或应用占用输出文件时使用独立产物目录：
dotnet build .\BarChip.sln --artifacts-path "$env:TEMP\BarChip-verify"
```

> 仅修改 `BarChip.View/FlowEditorWeb` 源码时需执行 `npm ci`、`npm run build`。回归验证一律在仓库外系统临时目录构建一次性验证程序，完成后删除，不向仓库提交测试工程。

### 1.2 模块分层与 19 项目职责

```mermaid
flowchart TB
    App["BarChip.App (入口 / Prism组合根 / 登录)"] --> View["BarChip.View (WPF页面 / ViewModel / Store / 设计器)"]
    View --> Flow["BarChip.Flow (Action / 脚本 / 调度 / 写库 / CSV导出)"]
    View --> Common["BarChip.Common (条件 / ResultItem / MeasurementRegistry / 评价 / 路径引擎)"]
    View --> Share["BarChip.Share & BarChip.Language (主题 / 控件 / 中英文)"]
    View --> Perm["BarChip.PermissionControl (认证 / 角色 / 权限LiteDB)"]
    Flow --> Engine["FlowEngine (netstandard2.0 通用流程引擎)"]
    Flow --> Common
    Flow --> DataAbs["BarChip.Data.Abstractions"]
    Flow --> HwAbs["BarChip.Hardware.Abstractions"]
    View --> Hw["BarChip.Hardware"] & Data["BarChip.Data"] & FileOp["FileOperation"]
    Hw --> HwCore["BarChip.Hardware.Core"] & Inst["Instrument"] & Spec["Spectrometer"] & Sw["BarChip.Switches"] & Tcp["TcpCommunication (netstandard2.0)"]
    Data --> DataAbs
    App --> WinApi["WinApi (CsWin32)"]
```

| 项目 | 核心职责与源码入口 |
| --- | --- |
| `BarChip.App` | [App.xaml.cs](BarChip.App/App.xaml.cs) 组合根、日志、主题、数据库工厂、硬件服务、登录与关闭协调。 |
| `BarChip.View` | `Profiles/NavigationModules.cs` 导航注册、`Store/TestModelStore.cs` 计划存储、`ViewModels/` 与 `Views/` 业务编排。 |
| `BarChip.Common` | 测试条件、`ResultItem`、`MeasurementRegistry`、`ResultMetadata`、`PointSourceCatalogue`、评价算法与路径引擎。 |
| `BarChip.Flow` | `ActionCatalog`、`FlowDefinitionBuilder`、`CSharpScriptService`、`OperationExecutionService`、`ProductionResultStore`、`CsvExportAction`。 |
| `FlowEngine` | `ProcessDefinition`、`StationDefinition`、`IProcessContext`、`ProcessRunner<T>`（`netstandard2.0`）。 |
| `BarChip.Hardware.Abstractions` | `StationDeviceBinding`、`StationSourceAssignment`、`IStationHardware`、`IPreflightDevices`、温控与物料交接契约。 |
| `BarChip.Hardware` | `HardwareModelCatalog`、`HardwareDriverRegistry`、`HardwareRuntimeService`（会话排队与借用连接）。 |
| `BarChip.Hardware.Core` | `ICommunication`、`InstrumentBase`、`HardwareModelAttribute`、`LanOption` / `SerialOption` / `CustomCommunicationOption`。 |
| `BarChip.Hardware.Visa` | `VisaOption`、`VisaCommunication`、`VisaResourceDiscovery`（GPIB / VXI-11 / USB-TMC）。 |
| `Instrument` | 源表（Keithley 2601B/2602B/2601B-PULSE/PSS 1304X）与 DMM（6500/7512）驱动与测量扩展。 |
| `Spectrometer` | 光谱仪（AQ6370/CY6362D/AE8600/MS9740）驱动、DFB/FP 分析与扫描扩展。 |
| `BarChip.Switches` | `IOpticalSwitch`、`IElectricalSwitch` 及厂商开关驱动接入。 |
| `TcpCommunication` | `ITcpCommunicationClient` 有序 JSON 帧队列与 AOP 拦截器（`netstandard2.0`）。 |
| `FileOperation` | `LocalStorage`、`IniFile` 与 `FileOperation.Csv` 通用/模板 CSV 导出。 |
| `BarChip.Data.Abstractions` / `BarChip.Data` | `IDatabaseServiceFactory`、`IDataService`、`QuerySpec<T>` 及 SQLite / SQL Server / Oracle / LiteDB 实现。 |
| `BarChip.PermissionControl` | 用户认证（PBKDF2）、`ApplicationPermissions`、`PermissionSession` 与 LiteDB 存储。 |
| `BarChip.Share` / `BarChip.Language` | `Resources.xaml` 全局画刷控件样式、Growl 宿主与 `LangService` 中英文资源。 |
| `WinApi` | `NativeMethods.txt` 驱动 CsWin32 自动生成 Win32 签名。 |

**本地配置与产物默认路径（`%LOCALAPPDATA%\Pss\Storage\`）**：
- `TestPlans\<计划名>.plan.json` 与 `.active`（当前启用计划与参数、曲线库、CSV 模板）；
- `Hardware\`（实体硬件目录）、`MachineTestSettings.json`、`DataStorageSettings.json`、`Theme`（`"Dark"`/`"Light"`）；
- `data.db`（权限 LiteDB；空库管理员 `admin` 首次启动设置密码或读环境变量 `PSS_BAR_ADMIN_PASSWORD`）；
- `ProductionRecords-v3.db`（默认生产 SQLite，实际连接配置在程序目录 `database.json`）；
- 报告默认输出 `文档\PSS BAR\Reports`；日志配置见程序目录 `log.json`（默认 `Logs/AppLog-.log` JSON 行）。

### 1.3 主题颜色使用规范（中性灰白 ＋ 克制蓝）

| Brush 键名 | 浅色 | 深色 | 用途 |
| --- | --- | --- | --- |
| `AppBackgroundBrush` | `#F5F6F8` | `#181818` | 页面工作区背景 |
| `SurfaceBrush` / `SurfaceAltBrush` | `#FFFFFF` / `#F0F1F3` | `#222222` / `#252525` | 主面板、图表画布、弹窗与次级容器 |
| `SidebarBrush` / `HeaderBrush` | `#F0F1F3` / `#FAFAFB` | `#141414` / `#141414` | 主导航侧栏、主窗及弹窗标题栏 |
| `SectionBrush` / `SectionHeaderBrush` | `#F5F6F8` / `#E9ECF0` | `#252525` / `#303030` | 卡片内条件分组正文与标题背景 |
| `ControlBrush` / `InputBrush` / `SurfaceElevatedBrush` | `#E9ECF0` / `#E0E4EA` | `#303030` / `#3A3A3A` | 普通按钮、输入底色、悬停态 |
| `TextPrimaryBrush` / `TextSecondaryBrush` | `#25282D` / `#5E6570` | `#E8E8EA` / `#B5B5B9` | 正文主色与次要说明文字 |
| `TitleBrush` (`AccentBrush`) / `OnAccentBrush` | `#2867C7` / `#FFFFFF` | `#2F6FC2` / `#FFFFFF` | 主操作按钮（保存/确定/登录）底色与白字图标 |
| `AccentHoverBrush` / `AccentPressedBrush` | `#2057AD` / `#19498E` | `#3576C4` / `#265CA1` | 主操作按钮悬停与按下态 |
| `SelectionSurfaceBrush` / `SelectionTextBrush` | `#E2EDFB` / `#204F89` | `#25364C` / `#DEEAFB` | 导航、工位、页签、下拉与列表行选中底色/文字 |
| `DangerBrush` / `SuccessBrush` / `WarningBrush` | `#B52E40` / `#126B38` / `#805600` | `#FF6B6B` / `#4ADE80` / `#FBBF24` | 错误、成功、警告语义状态 |

> **关键规则**：所有画刷统一使用 `DynamicResource`，继承 [BarChip.Share/Resources.xaml](BarChip.Share/Resources.xaml) 中的 `ButtonSecondary`、`ButtonAccent`、`ComboBoxOption`，不直接写死 `Background` 覆盖悬停/禁用状态；选中项配 `SelectionTextBrush` 与侧边强调条；非 DI 场景提示统一用 `GrowlNotificationService.Default`（固定 `HomePage` Token）。

---

## 第二章 应用启动、配置模型与 WPF 页面开发

### 2.1 应用启动与草稿快照隔离

1. **启动顺序**：`App.OnStartup` 恢复主题/语言 → `App.RegisterTypes` 注册日志/数据库工厂/硬件服务/`AppContext`/路径模板/CSV 导出/生产存储 → `CreateShell` & 登录框认证 → `HomePageViewModel` 按权限加载菜单与按需模块 → `OperationViewModel` 并行加载当前计划并刷新当天统计 → 打开流程编辑器或启动生产时按需加载 `ActionCatalog`。
2. **计划与草稿隔离**：`TestModelStore` 枚举计划并按需读取，`TestPlanFile` 在文件锁内原子替换 `Condition`、`StationPlots`、`CsvTemplate` 片段；编辑页实现 `IModelDraft` 与 `IModelDraftCheckpoint`。反序列化使用 `ConfigurationJson` 白名单；保存和运行前共用 `StationTestSettings.ValidateConditions()`（`IConditionValidatable`）与 `Validate()`。

### 2.2 教程：给现有条件增加可编辑字段

以给计划公共参数增加「采集后等待时间（ms）」为例：

1. **在 [CommonTestSettings.cs](BarChip.Common/Models/CommonTestSettings.cs) 添加属性与校验**：
   ```csharp
   /// <summary>采集完成后等待稳定的时间，单位为 ms。</summary>
   public int PostSampleDelayMs { get; set => SetProperty(ref field, value); }

   // 在 GetValidationErrors() 中补充：
   if (PostSampleDelayMs < 0)
       yield return (nameof(PostSampleDelayMs), "CommonTestNonnegativeValue");
   ```
2. **在 [CommonTestSettingsView.xaml](BarChip.View/Views/CommonTestSettingsView.xaml) 添加绑定控件，并同步补充中英文语言资源**：
   ```xml
   <Grid Margin="0,3">
       <Grid.ColumnDefinitions>
           <ColumnDefinition Width="165" />
           <ColumnDefinition Width="*" />
       </Grid.ColumnDefinitions>
       <TextBlock
           Text="{DynamicResource CommonTestPostSampleDelay}"
           Style="{StaticResource CommonParameterLabel}" />
       <StackPanel Grid.Column="1">
           <hc:NumericUpDown
               Style="{StaticResource ParameterNumberInput}"
               Minimum="0"
               DecimalPlaces="0"
               Value="{Binding Parameters.PostSampleDelayMs, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}" />
           <TextBlock
               Style="{StaticResource CommonParameterError}"
               Text="{Binding [PostSampleDelayMs], Mode=OneWay}" />
       </StackPanel>
   </Grid>
   ```
3. **在 Action 中读取冻结快照**：
   ```csharp
   var delay = context.GetCommonSettings<ITestPlanSettings>().CommonTestSettings.PostSampleDelayMs;
   await context.WaitIfPausedAsync(cancellationToken);
   if (delay > 0) await Task.Delay(delay, cancellationToken);
   ```

> **增加受权限控制的 WPF 页面**：新建 View（设置 `d:DataContext`）与 ViewModel → 在对应 Prism 模块 `RegisterTypes` 中调用 `containerRegistry.RegisterForNavigation<SampleSettingsView, SampleSettingsViewModel>()` → 在 [ApplicationPermissions.cs](BarChip.PermissionControl/ApplicationPermissions.cs) 注册权限码、主导航菜单在 [menus.json](BarChip.View/Settings/menus.json) 添加 `code` 与 `viewName` → ViewModel 内使用 `PermissionSession.Current` 鉴权并用 `INotificationService` 发 `HomePage` 提示。

### 2.3 Action 之外（ViewModel / 后台服务 / 独立工具）读取全部系统参数

| 要读取的内容 | Action 外读取方式（注入 `BarChip.View.Store.AppContext` 及服务） |
| --- | --- |
| 等待初始化完成 | `await appContext.InitParam;` |
| 当前编辑态计划与公共参数 | `var plan = appContext.Condition!; var common = plan.CommonTestSettings; var chips = plan.OperationCondition.SelectedMagazine.ChipsPerBar;` |
| 冻结运行快照（准备给无 UI 算法） | `var snapshot = appContext.CaptureRuntimeCondition(useSavedChipCount: true);`<br>`StationTestSettings settings = snapshot.EnabledStations.Single(s => s.Id == stationId);`<br>`settings.PrepareForRun(); var points = PointSourceCatalogue.Capture(settings);` |
| 指定工位条件（或工位子页基类） | 继承 `StationPageViewModel` 直接取 `Station`；或 `plan.StationConditions.Single(s => s.Id == stationId)` |
| 机台设置 / 数据存储 | `await appContext.MachineTestSettingsStore.ReadAsync(ct)` / `await appContext.DataStorage.ReadAsync(ct)` |
| 脱离运行上下文解析流程节点文本参数 | `var desc = actionCatalog.Find(node.GetActionId())!.Parameters.Single(p => p.Key == key);`<br>`desc.TryConvert(node.Parameters.GetValueOrDefault(key, desc.DefaultText), out var value, out var error);` |
| 独立控制台程序读取本地配置 JSON | `var machine = await LocalStorage.Instance.GetAsync<MachineTestSettings>("MachineTestSettings.json") ?? new();`<br>`var storage = await LocalStorage.Instance.GetAsync<DataStorageSettings>("DataStorageSettings.json") ?? new();` |

#### 2.3.1 先区分“配置参数”和“本次运行数据”

`IProcessContext` 是流程执行器为 Action 创建的上下文。只有 `ExecuteAsync(IProcessContext context, ...)` 内部才能调用 `GetCommonSettings<T>()`、`GetStationSettings<T>()` 和 `GetData<T>()`。ViewModel、后台 Service 或独立工具没有这个 `context`，不能在外部重新调用 `context.GetData<OperationRunData>()`。

Action 外读取时按下面的来源选择：

| 数据 | Action 外部来源 |
| --- | --- |
| 当前编辑中的测试计划 | `AppContext.Condition`，包括 `CommonTestSettings`、料盒规格和 `StationConditions` |
| 准备运行的冻结条件 | `AppContext.CaptureRuntimeCondition(...)`，然后从快照中选择工位并调用 `PrepareForRun()` |
| 本次 Bar、Chip、当前测点和结果 | 由运行协调器把 `OperationRunData` 传给外部 Service；它不会自动出现在 `AppContext` 中 |
| 独立程序的本地配置 | 读取 `Param`、`MachineTestSettings.json` 和 `DataStorageSettings.json`，再执行与宿主相同的初始化和校验 |

`OperationRunData.Settings` 是本次运行实际使用的 `StationTestSettings` 快照。外部代码如果只需要测试条件，应优先接收 `StationTestSettings`；如果还需要 `BarName`、`ChipNumber`、`CurrentPoint` 或 `Result`，应接收完整的 `OperationRunData`。

#### 2.3.2 ViewModel 中读取当前工位的全部条件

WPF 页面通常注入共享的 `BarChip.View.Store.AppContext`。工位参数页可以继承 `StationPageViewModel`，基类在导航时把当前工位放入 `Station`。下面的示例读取编辑态配置，适合页面展示和校验；页面启动异步读取前必须等待 `InitParam`。

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Flow.Runtime;
using AppContext = BarChip.View.Store.AppContext;
using BarChip.View.ViewModels;

public sealed class ConditionPreviewViewModel(AppContext context)
    : StationPageViewModel(context)
{
    public async Task<ConditionPreview> ReadAsync(CancellationToken token)
    {
        await context.InitParam.ConfigureAwait(false);
        token.ThrowIfCancellationRequested();

        var plan = context.Condition
            ?? throw new InvalidOperationException("测试计划尚未加载。");
        var station = Station
            ?? throw new InvalidOperationException("当前页面尚未选择工位。");
        var settings = (StationTestSettings)station;
        var runtime = (IStationRuntimeSettings)station;

        // 编辑态数据适合展示。正式运行前请改用 CaptureRuntimeCondition 快照。
        var testPlan = (ITestPlanSettings)plan;
        var machine = await context.MachineTestSettingsStore.ReadAsync(token);
        var liv = settings.GetLivCondition(livIndex: 1);
        var vfGroup = liv.Metering.Find(DataType.Vf);

        return new ConditionPreview(
            testPlan.CommonTestSettings,
            testPlan.ChipsPerBar,
            machine.LineFrequencyHz,
            runtime.StationId,
            runtime.StationIndex,
            runtime.StationName,
            settings,
            liv,
            settings.GetEaCondition(eaIndex: 1),
            settings.GetSoaCondition(soaIndex: 1),
            settings.IrVrCondition.IrScan,
            settings.IrVrCondition.VrScan,
            settings.SpectralCondition,
            vfGroup,
            settings.DivergenceCondition,
            settings.TemperatureCondition);
    }
}

public sealed record ConditionPreview(
    CommonTestSettings Common,
    int ChipsPerBar,
    int LineFrequencyHz,
    Guid StationId,
    int StationIndex,
    string StationName,
    StationTestSettings Settings,
    LivCondition Liv,
    EaCondition Ea,
    SoaCondition Soa,
    IrVrScanCondition IrScan,
    IrVrScanCondition VrScan,
    SpectralCondition? Spectral,
    ConditionItem? VfGroup,
    DivergenceCondition Divergence,
    TemperatureCondition Temperature);
```

`IrScan`、`VrScan` 和 `VfGroup` 分别使用项目中的 `IrVrScanCondition` 和 `ConditionItem` 类型。`StationPageViewModel` 页面可以直接使用 `Station`，无需再次按工位 ID 查询；页面导航结束后不要长期缓存旧的 `Station` 引用。

#### 2.3.3 后台 Service 中读取运行快照和 `OperationRunData`

后台 Service 不应依赖某个页面的编辑对象来执行测量。生产启动流程会先复制配置并准备运行快照，Service 应接收快照或 `OperationRunData`。`CaptureRuntimeCondition` 和 `MachineTestSettingsStore` 当前是 `BarChip.View` 内部 API，因此下面的 Service 示例放在 `BarChip.View` 程序集中。

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Flow.Operation;
using BarChip.Flow.Runtime;
using AppContext = BarChip.View.Store.AppContext;

public sealed class ExternalConditionReader(AppContext context)
{
    public async Task<RuntimeStationInput> CaptureStationAsync(
        Guid stationId,
        CancellationToken token)
    {
        await context.InitParam.ConfigureAwait(false);
        token.ThrowIfCancellationRequested();

        // 复制出独立快照，避免后台算法读取到页面正在修改的对象。
        var snapshot = context.CaptureRuntimeCondition(useSavedChipCount: true);
        var station = snapshot.EnabledStations.Single(s => s.Id == stationId);
        station.PrepareForRun();

        var plan = (ITestPlanSettings)snapshot;
        var machine = await context.MachineTestSettingsStore.ReadAsync(token);
        var runtime = (IStationRuntimeSettings)station;
        var settings = (StationTestSettings)station;
        var liv = settings.GetLivCondition(livIndex: 1);
        var vfGroup = liv.Metering.Find(DataType.Vf);

        return new RuntimeStationInput(
            plan.CommonTestSettings,
            plan.ChipsPerBar,
            machine,
            runtime,
            settings,
            liv,
            settings.GetEaCondition(eaIndex: 1),
            settings.GetSoaCondition(soaIndex: 1),
            settings.IrVrCondition.IrScan,
            settings.IrVrCondition.VrScan,
            settings.SpectralCondition,
            vfGroup,
            settings.DivergenceCondition,
            settings.TemperatureCondition);
    }

    // 运行期间需要 Bar、Chip、测点或结果时，从调用方接收 OperationRunData。
    public static RunInput ReadRun(
        OperationRunData run,
        ITestPlanSettings plan,
        IMachineTestConfiguration machine,
        IStationRuntimeSettings station)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(station);
        var settings = run.Settings;
        var liv = settings.GetLivCondition(livIndex: 1);

        return new RunInput(
            plan.CommonTestSettings,
            plan.ChipsPerBar,
            machine.MachineTestSettings,
            station,
            run.StationId,
            run.StationIndex,
            run.BarName,
            run.ChipNumber,
            run.PointPlan,
            run.CurrentPoint,
            run.Result,
            settings,
            liv,
            settings.GetEaCondition(eaIndex: 1),
            settings.GetSoaCondition(soaIndex: 1),
            settings.IrVrCondition.IrScan,
            settings.IrVrCondition.VrScan,
            settings.SpectralCondition,
            liv.Metering.Find(DataType.Vf),
            settings.DivergenceCondition,
            settings.TemperatureCondition);
    }
}

public sealed record RuntimeStationInput(
    CommonTestSettings Common,
    int ChipsPerBar,
    MachineTestSettings Machine,
    IStationRuntimeSettings Station,
    StationTestSettings Settings,
    LivCondition Liv,
    EaCondition Ea,
    SoaCondition Soa,
    IrVrScanCondition IrScan,
    IrVrScanCondition VrScan,
    SpectralCondition? Spectral,
    ConditionItem? VfGroup,
    DivergenceCondition Divergence,
    TemperatureCondition Temperature);

public sealed record RunInput(
    CommonTestSettings Common,
    int ChipsPerBar,
    MachineTestSettings Machine,
    IStationRuntimeSettings Station,
    Guid StationId,
    int StationIndex,
    string BarName,
    int ChipNumber,
    PointPlan PointPlan,
    MeasurementPoint? CurrentPoint,
    ResultItem Result,
    StationTestSettings Settings,
    LivCondition Liv,
    EaCondition Ea,
    SoaCondition Soa,
    IrVrScanCondition IrScan,
    IrVrScanCondition VrScan,
    SpectralCondition? Spectral,
    ConditionItem? VfGroup,
    DivergenceCondition Divergence,
    TemperatureCondition Temperature);
```

运行协调器调用 Service 时直接传入当前运行对象及同一份公共、机台和工位快照，例如 `ExternalConditionReader.ReadRun(runData, plan, machine, station)`。不要在 Service 中从 `AppContext.Condition` 重新查找条件，因为那可能是编辑态对象，也可能已经与本次运行的快照不同。

#### 2.3.4 独立控制台工具读取本地配置

独立工具没有 WPF 的 `AppContext` 时，读取宿主使用的三个配置文件。测试计划中的 `MachineTestSettings` 和 `DataStorageSettings` 标记为 `JsonIgnore`，所以机台设置和数据存储设置必须单独读取。配置路径由 `LocalStorage` 统一定位到 `%LocalAppData%\\Pss\\Storage`。

```csharp
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Flow.Runtime;
using BarChip.View.Conditions;
using FileOperation;

var plan = await LocalStorage.Instance.GetAsync<ProcessCondition>("Param")
    ?? throw new InvalidDataException("找不到测试计划 Param。");
plan.NormalizeStations();

var machine = await LocalStorage.Instance.GetAsync<MachineTestSettings>("MachineTestSettings.json")
    ?? new MachineTestSettings();
if (!machine.IsValid())
    throw new InvalidDataException("机台测试设置无效。");

var storage = await LocalStorage.Instance.GetAsync<DataStorageSettings>("DataStorageSettings.json")
    ?? new DataStorageSettings();

var station = plan.EnabledStations.Single(s => s.Id == stationId);
station.PrepareForRun();
var settings = (StationTestSettings)station;
var runtime = (IStationRuntimeSettings)station;
var testPlan = (ITestPlanSettings)plan;

var liv = settings.GetLivCondition(livIndex: 1);
var ea = settings.GetEaCondition(eaIndex: 1);
var soa = settings.GetSoaCondition(soaIndex: 1);
var irScan = settings.IrVrCondition.IrScan;
var vrScan = settings.IrVrCondition.VrScan;
var osa = settings.SpectralCondition;
var vfGroup = liv.Metering.Find(DataType.Vf);
var divergence = settings.DivergenceCondition;
var temp = settings.TemperatureCondition;

Console.WriteLine($"工位 {runtime.StationName} [{runtime.StationIndex}]，" +
                  $"每 Bar {testPlan.ChipsPerBar} 颗，市电 {machine.LineFrequencyHz} Hz，" +
                  $"本地数据目录 {storage.LocalPath}");
```

独立工具只能读取已经保存到本地的配置，无法得到正在运行中的 `OperationRunData`。如果工具需要本次运行的 `Bar`、`Chip` 或结果，应由宿主在运行结束后导出 `OperationRunData` 的结果数据，或通过明确的进程间接口传递，而不是尝试构造一个假的 `IProcessContext`。

#### 2.3.5 Action 外获取设备与设备租约

Action 内通过 `IStationHardware.AcquireAsync(context, requests, token)` 按当前流程上下文解析工位设备。ViewModel 和普通 Service 没有 `IProcessContext`，不能调用这条重载；同一应用进程中的 Action 外操作使用注入的 `HardwareService.DeviceRuntime`，先由工位绑定找到已连接设备，再申请独占租约。连接由 `HardwareService` 管理，租约释放只归还设备占用，不关闭共享连接。

所有设备类型都通过同一个 `IStationDevicesLease` 取得对应接口：

| 绑定类型 | 获取接口 |
| --- | --- |
| 源表 `SourceMeter` | `lease.GetSourceMeter(key)`，需要通道时再调用 `.Channel(channelNumber)` |
| 光谱仪 `Spectrometer` | `lease.GetSpectrometer(key)` |
| 运动控制器 `MotionController` | `lease.GetMotionController(key)` |
| 数字万用表 `DigitalMultimeter` | `lease.GetDigitalMultimeter(key)` |
| 光开关 `OpticalSwitch` | `lease.GetOpticalSwitch(key)` |
| 电开关 `ElectricalSwitch` | `lease.GetElectricalSwitch(key)` |

取得的接口只能在租约有效期间使用。一个操作要同时使用多台设备时，把它们放进同一次申请，再用一个 `using` 作用域包住整个操作。工位源表用途与通道号可由 `IStationHardwareBindings.FindSource(StationSourceRole.LdOutput)` 读取。

**ViewModel 页面**通常注入应用共享的 `HardwareService`。下面的参数页示例通过当前工位的 `LdOutput` 绑定临时申请源表，适用于校准或诊断。`OnUiAsync`、`StationDevices` 和 `HardwareService.Describe` 是 `BarChip.View` 程序集内 API，所以该解析代码应放在应用内的 ViewModel 或 Service 中。

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BarChip.Hardware.Abstractions;
using BarChip.View.Services.Devices;
using BarChip.View.ViewModels;
using Instrument.Interfaces;
using AppContext = BarChip.View.Store.AppContext;

public sealed class StationDiagnosticViewModel(
    AppContext context,
    HardwareService hardware) : StationPageViewModel(context)
{
    public async Task ReadSourceAsync(CancellationToken token)
    {
        var station = (IStationHardwareBindings)(Station
            ?? throw new InvalidOperationException("当前页面尚未选择工位。"));
        var (binding, channelNumber) = station.FindSource(StationSourceRole.LdOutput)
            ?? throw new InvalidOperationException("当前工位未配置 LD 源表用途。");

        var device = await hardware.OnUiAsync(async () =>
        {
            await hardware.InitializeAsync();
            var endpoint = hardware.StationDevices.Single(item => item.Id == binding.DeviceId);
            return HardwareService.Describe(endpoint);
        });

        var devices = new Dictionary<string, HardwareDevice>
        {
            [binding.Key] = device
        };
        using var lease = await hardware.DeviceRuntime.AcquireAsync(this, devices, token);
        ISourceMeter sourceMeter = lease.GetSourceMeter(binding.Key);
        var channel = sourceMeter.Channel(channelNumber);

        // 在此对 channel 执行本次校准或诊断操作。
        _ = channel;
    }
}
```

页面只查看连接状态而不操作驱动时，可以调用 `await hardware.InitializeAsync()`，再读 `hardware.GetRuntime(deviceId)` 与 `hardware.DeviceRuntime.GetConnectionState(deviceId)`。连接和断开仍调用 `ConnectAsync`、`DisconnectAsync`，不要自行打开或释放底层通信会话。

页面命令触发的手动测量、校准或诊断也要在顶层任务中登记 `RunCoordinator.Shared`，并让登记覆盖整个租约使用范围。

**应用内后台 Service**接收运行快照中的 `IStationRuntimeSettings` 或 `IStationHardwareBindings`，不从编辑态 `AppContext.Condition` 重新找设备。以下辅助方法按工位 Key 和设备类别解析多个设备，再一次申请租约。该方法位于 `BarChip.View` 程序集，因此可以使用其中的目录解析 API。

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BarChip.Hardware.Abstractions;
using BarChip.View.Services.Devices;

public sealed class StationDeviceService(HardwareService hardware)
{
    public async Task<IStationDevicesLease> AcquireAsync(
        IStationHardwareBindings station,
        IReadOnlyCollection<StationDeviceRequest> requests,
        CancellationToken token)
    {
        var devices = await hardware.OnUiAsync(async () =>
        {
            await hardware.InitializeAsync();
            return requests.ToDictionary(
                request => request.Key,
                request =>
                {
                    var binding = station.DeviceBindings.SingleOrDefault(item =>
                        item.Key == request.Key && item.Kind == request.Kind)
                        ?? throw new InvalidOperationException($"工位未配置 {request.Kind} 设备 {request.Key}。");
                    var endpoint = hardware.StationDevices.Single(item => item.Id == binding.DeviceId);
                    return HardwareService.Describe(endpoint);
                },
                StringComparer.Ordinal);
        });

        // owner 每次单独创建，调用方负责 Dispose 返回的租约。
        return await hardware.DeviceRuntime.AcquireAsync(new object(), devices, token);
    }
}
```

调用方传入冻结工位快照并在同一租约中申请所需设备：

```csharp
using var lease = await deviceService.AcquireAsync(
    runtimeInput.Station,
    [
        new(StationDeviceKinds.SourceMeter, "smu1"),
        new(StationDeviceKinds.Spectrometer, "osa1"),
        new(StationDeviceKinds.OpticalSwitch, "opticalSwitch1")
    ],
    cancellationToken);

var sourceMeter = lease.GetSourceMeter("smu1");
var spectrometer = lease.GetSpectrometer("osa1");
var opticalSwitch = lease.GetOpticalSwitch("opticalSwitch1");
```

生产测量 Action 仍应使用注入的 `IStationHardware` 并传入当前 `IProcessContext`。这条路径会按流程快照校验绑定和量程，也会遵守流程暂停与取消；Action 外 `DeviceRuntime` 示例面向校准、诊断或独立后台操作。

后台长操作应在顶层任务中通过 `RunCoordinator.Shared.Register(...)` 登记取消回调，登记范围覆盖设备租约的整个 `using` 作用域。这样应用退出时会等待正在执行的设备操作释放租约后再结束。

**独立进程**从 `LocalStorage` 读取 `Hardware` 只能得到设备配置，不会得到主应用中的连接、驱动实例或活动租约。当前项目没有跨进程设备代理接口。若工具需要实际控制设备，应由主应用内的后台 Service 代为执行并通过明确的 IPC/RPC 接口传递请求；或者让独立程序自行拥有连接和 `HardwareRuntimeService`，自行建立会话后再用 `AcquireAsync(owner, devices, token)` 获取租约。后一种方式与主应用互相独立，不能同时连接同一台物理仪器。

独立进程已自行建立运行时会话并准备好 `HardwareDevice` 描述后，租约后的接口获取方式仍使用本节开头的六类 getter：

```csharp
var devices = new Dictionary<string, HardwareDevice>
{
    [deviceKey] = connectedDevice
};
using var lease = await deviceRuntime.AcquireAsync(new object(), devices, cancellationToken);
var sourceMeter = lease.GetSourceMeter(deviceKey);
```

只读取硬件配置的例子见 2.3.4，不能把 `HardwareInfo` 当作已连接的驱动接口。

#### 2.3.6 三种场景的选择规则

| 场景 | 推荐入口 | 适用内容 |
| --- | --- | --- |
| WPF ViewModel | 注入 `AppContext`，等待 `InitParam`，从 `Condition` 或 `Station` 读取 | 页面展示、编辑、字段校验 |
| `BarChip.View` 后台 Service | 使用 `CaptureRuntimeCondition`，把 `StationTestSettings` 或 `OperationRunData` 传入算法 | 运行前快照、测量算法、结果处理 |
| 独立控制台/外部程序集 | 使用 `LocalStorage` 读取 `Param` 和独立 JSON，再执行 `NormalizeStations` / `PrepareForRun` | 离线检查、导入导出、离线计算 |

需要 `BarName`、`ChipNumber`、`CurrentPoint`、`Result` 时，唯一可靠的来源是当前 `OperationRunData`。需要 `CommonTestSettings`、`MachineTestSettings`、工位绑定或温控条件时，应从同一份运行快照读取，确保算法使用的参数与流程实际使用的参数一致。

---

## 第三章 Action、流程编排、C# 脚本与 `FlowEngine`

### 3.1 从零编写 Action 与元数据全表

`ActionCatalog` 扫描程序集收集 `IFlowAction`，Prism 按瞬态解析，**只允许一个公开构造函数**。

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using BarChip.Common.Models;
using BarChip.Flow.Operation;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction("example.inspect-chip", "查看样片上下文",
    Display = "输出工位、样片及计划参数。", SupportsScript = true)]
public sealed class InspectChipAction : BaseAction
{
    public override string Name => "查看样片上下文";

    [FlowParameter("日志标签", Required = true, DefaultValue = "样片", Order = 1)]
    public string Label { get; set; } = "样片";

    [FlowParameter("等待毫秒", DefaultValue = 0, Minimum = 0, Maximum = 5000, Order = 2)]
    public int DelayMs { get; set; }

    [FlowParameter("执行次数", DefaultValue = 1, Minimum = 1, Maximum = 5, Order = 3)]
    public int ActionTimes { get; set; } = 1;

    public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        await context.WaitIfPausedAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var run = context.GetData<OperationRunData>();
        var plan = context.GetCommonSettings<ITestPlanSettings>();
        var machine = context.GetCommonSettings<IMachineTestConfiguration>().MachineTestSettings;
        context.Log($"{Label} {run.BarName}/{run.ChipNumber}，工位 {run.StationName}，"
            + $"计划每 Bar {plan.ChipsPerBar} 颗，本次 {run.ChipCount} 颗，市电 {machine.LineFrequencyHz} Hz。");
        if (DelayMs > 0) await Task.Delay(DelayMs, cancellationToken);
    }
}
```

| 特性 / 成员 | 作用 |
| --- | --- |
| `Scope` | `Station`（工位）、`Preflight`（总流程预检）、`Shared`（开始/结束边界） |
| `Availability` | `Production`（正式可用）、`Demonstration`（演示，生产可跑模拟）、`Unimplemented`（运行/预检拒绝） |
| `PointSource` | 让执行器按来源测点逐点调用 Action；LIV 结果通过 `LivCondition.PointId` 与 `OperationRunData` 的记录方法绑定 |
| `RequiresCurve` / `SingleScanOnly` | 强制提交当前图表曲线 / 锁定单轮扫描 |
| `SupportsScript` / `IsCondition` | 允许切换 Roslyn C# 脚本 / 开启「条件不满足」出口 |
| `DeferredAfterBar` / `IDeferredBarAction` | 整根 Bar 完成后由 `OperationExecutionService` 统一异步执行 |
| `IStationFlowNodeValidator` | 准备阶段自定义校验节点与工位设置匹配性 |
| `BaseAction.Enable` | 节点禁用时跳过执行并沿成功出口继续 |

### 3.2 Action 内读取 6 层参数与全部工位条件

```csharp
var plan = context.GetCommonSettings<ITestPlanSettings>();       // plan.CommonTestSettings, plan.ChipsPerBar
var machine = context.GetCommonSettings<IMachineTestConfiguration>().MachineTestSettings; // LineFrequencyHz 等
var station = context.GetStationSettings<IStationRuntimeSettings>(); // StationId、StationIndex（零基）、StationName、设备绑定与温控快照
var run = context.GetData<OperationRunData>();                     // StationId、StationIndex，以及 Bar/Chip/PointPlan/CurrentPoint/Result
var settings = run.Settings;                                       // StationTestSettings 测试条件快照

var liv = settings.GetLivCondition(livIndex); // index 从 1 开始，对应页签顺序
var ea = settings.GetEaCondition(eaIndex);
var soa = settings.GetSoaCondition(soaIndex);
var irScan = settings.IrVrCondition.IrScan;
var vrScan = settings.IrVrCondition.VrScan;
var osa = settings.SpectralCondition;
var vfGroup = liv.Metering.Find(DataType.Vf);
var divergence = settings.DivergenceCondition;
var temp = settings.TemperatureCondition;
```

`StationIndex` 由工位配置的 `StationInfo.Index` 提供，零基计数；自定义宿主没有索引时使用 `-1`。工位 Action 可从 `IStationRuntimeSettings` 或 `OperationRunData` 读取此运行期元数据。

| 条件对象 | 关键属性 | 单位与驱动换算 |
| --- | --- | --- |
| `LivCondition` | `StartCurrent`/`EndCurrent`/`StepCurrent`、`TimingMode`、`PulseWidth`/`PulsePeriod`/`ContinuousPeriod`、`*SamplingDelay`、`IntegrationTime`、`EaBias`/`SoaBias`、4 类量程、`Metering` | 电流 **mA** (`÷1000 → A`)、电压 **V**、时间 **μs** (`StationExtension.FromMicroseconds`) |
| `EaCondition` / `EaPointCondition` | `ScanEnabled`、`StartVoltage`/`StepVoltage`/`EndVoltage`、`LdCurrent`、`SoaBias`、`CurrentRangeSelection`、`Points` | 电压 **V**、电流 **mA**、时间 **μs** |
| `SoaCondition` / `SoaPointCondition` | `Enabled`、`StartCurrent`/`EndCurrent`/`StepCurrent`、`LdCurrent`、`EaBias`、`Linearity`/`Kink`/`Resistance`、`Points` | 电流 **mA**、时间 **μs** |
| `IrVrCondition` | `IrScan`（Start/Step/End 为 **V**）、`VrScan`（**μA** `÷1e6 → A`）、`Interval`/`Sampling`/`Integration`（**μs**）、`Points` | Ir **V**、Vr **μA**、时间 **μs** |
| `SpectralCondition` / `SpectralPointCondition` | `AnalysisMode` (DFB/FP)、`CenterWavelength`/`Span`/`Mask`、`Resolution`/`Sensitivity`/`VideoBandwidthHz`、`ConditionItems`、`WavelengthDifferenceRules` | 波长 **nm**、带宽 **Hz** |
| `DivergenceCondition` | `StartAngle`/`EndAngle` (**°**)、`PeakPowerRatio` (**%**)、`UseIthOffset`、`LdCurrent` (**mA**) | 角度 **°**、电流 **mA** |
| `TemperatureCondition` / `Calibration` | `Mode`、`TargetTemperature`/`LowerTolerance`/`UpperTolerance` (**°C**)、`Calibration` 线性校准系数与偏移 | 积分时间换算 NPLC：`Math.Clamp(integrationUs / 1e6 * machine.LineFrequencyHz, 0.001, 25)` |

> 通用/无宿主环境可用 `context.TryGetCommonSettings<T>()` 与 `context.TryGetStationSettings<T>()`。总流程预检 Action 使用 `context.GetData<ProductionPreflightData>().Stations` 并调用 `data.Reject(context, reason)` 拒绝放行；共享边界 Action 使用 `if (context.GetData<object>() is OperationRunData run) ... else if (... is ProductionPreflightData preflight) ...`。

### 3.3 完整示例：逐点按指定电流采集 Vf（含 Ith 偏移、量程校验与关断）

```csharp
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Flow.Measurements;
using BarChip.Flow.Operation;
using BarChip.Hardware.Abstractions;
using FlowEngine;
using Instrument.Interfaces;
using Instrument.Models;
using Instrument.Units;

namespace BarChip.Flow.Actions;

[FlowAction("example.fixed-current-vf", "定电流采集 Vf", PointSource = VfPoint.SourceId)]
public sealed class MeasureFixedCurrentVfAction(IStationHardware hardware) : BaseAction
{
    public override string Name => "定电流采集 Vf";

    [FlowParameter("输出电压限制 (V)", DefaultValue = 5d, Minimum = 0.1, Order = 1)]
    public double VoltageLimitVolts { get; set; } = 5;

    [FlowParameter("积分时间 (NPLC)", DefaultValue = 1d, Minimum = 0.001, Order = 2)]
    public double IntegrationNplc { get; set; } = 1;

    [FlowParameter("LIV 条件索引", DefaultValue = 1, Minimum = 1, Order = 3)]
    public int LivIndex { get; set; } = 1;

    public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        await context.WaitIfPausedAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var run = context.GetData<OperationRunData>();
        var point = run.CurrentPoint ?? throw new InvalidOperationException("缺少当前 Vf 测点。");
        var condition = point.Configuration<CustomConditionItem>();
        if (condition.AddFunItem?.AddMode is not FuncAddMode.SpecifiedCur)
            throw new InvalidOperationException($"测点 {point.Name} 需要设置为指定电流。");

        var currentMa = condition.Value;
        if (condition is SingleConditionWithIth { IthEnable: true })
        {
            var livPoint = run.PointPlan.Points(LivScanResult.SourceId).Single(p => p.Name == "常温 LIV");
            currentMa += run.Result.LivResults.SingleOrDefault(scan => scan.PointId == livPoint.PointId)?.Ith
                ?? throw new InvalidOperationException("请先执行常温 LIV 节点并保存当前 Chip 的 Ith。");
        }

        var station = context.GetStationSettings<IStationHardwareBindings>();
        var (binding, position) = station.FindSource(StationSourceRole.LdOutput)
            ?? throw new InvalidOperationException("请设置 LD 输出设备和物理通道。");
        var liv = run.Settings.GetLivCondition(LivIndex);
        var currentRange = RequireRange(liv.CurrentRange, binding.Key, SourceRangeRole.Current);
        var voltageRange = RequireRange(liv.VoltageRange, binding.Key, SourceRangeRole.Voltage);
        var sourceRangeAmps = UnitCatalog.ParseValue(currentRange.Value, currentRange.UnitCode, QuantityKind.ElectricCurrent).In(UnitId.Ampere).Value;
        var voltageRangeVolts = UnitCatalog.ParseValue(voltageRange.Value, voltageRange.UnitCode, QuantityKind.Voltage).In(UnitId.Volt).Value;
        var targetAmps = new PhysicalValue((decimal)currentMa, UnitId.Milliampere).In(UnitId.Ampere).Value;
        if (targetAmps > sourceRangeAmps) throw new InvalidOperationException("目标电流超出已选择的源量程。");

        var request = new StationDeviceRequest(StationDeviceKinds.SourceMeter, binding.Key)
        {
            Ranges = new[] { currentRange, voltageRange }
        };
        using var devices = await hardware.AcquireAsync(context, new[] { request }, cancellationToken);
        var channel = devices.GetSourceMeter(binding.Key).Channel(position);
        var source = new SmuSourceSettings(SourceMode.Current, VoltageLimitVolts) { SourceRange = (double)sourceRangeAmps };
        var measurement = new SmuMeasurementSettings { VoltageRangeVolts = (double)voltageRangeVolts, Nplc = IntegrationNplc };

        var reading = SourceMeterMeasurements.Measure(channel, (double)targetAmps, source, measurement, cancellationToken);
        run.RecordPoint(result => result.VfPoints, new VfPoint { Voltage = reading.VoltageVolts });
    }

    private static SourceRangeRequest RequireRange(InstrumentRange? range, string key, SourceRangeRole role)
    {
        if (range is null || range.DeviceKey != key || range.ModelId is null || range.RangeId is null || range.CapabilityVersion is null)
            throw new InvalidOperationException($"请在当前 LD 源表上重选并保存 {role} 档位。");
        return new SourceRangeRequest(role, range.ModelId, range.RangeId, range.CapabilityVersion, range.DecimalValue, range.Unit);
    }
}
```

### 3.4 C# 节点脚本、条件分支与总流程预检节点

- **节点脚本（`FlowScriptGlobals`）**：内置 `Context`、`Run`、`Parameters["属性名"]`、`Hardware`、`AcquireDevicesAsync(...)`、`ResolveFilePath(...)`、`CancellationToken`（且自动导入 `Spectrometer.Interfaces` 等常用命名空间）。
  ```csharp
  await Context.WaitIfPausedAsync(CancellationToken);
  int index = (int)Parameters["Index"]!;
  var liv = Run.Settings.GetLivCondition(index);
  using var devices = await AcquireDevicesAsync(new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu1"));
  var smu = devices.GetSourceMeter("smu1");
  Context.Log($"芯片 {Run.ChipNumber}，起始电流 {liv.StartCurrent} mA，源表 {smu.Identity}");
  ```
- **条件分支与主动终止**：条件节点写 `Context.SelectOutput(ok ? FlowOutput.Success : FlowOutput.ConditionNotMet);`；异常会进 `Error` 连线（恢复节点可读 `context.LastError`）；主动提前结束流程调用 `context.EndFlow("原因")` 并立即返回。
- **跨工位信号**：`WaitSignalAction` 声明 `SignalName`（支持 `InitialPermit` 与超时）；`PublishSignalAction.Target` 设为 `目标工位GUID/信号名`，正式多工位运行时通过 `FlowSignalSession` 协调（注意在调用信号节点前应释放持有的设备租约）。
- **总流程预检条件节点**：
  ```csharp
  [FlowAction("example.preflight-chip-count", "检查测试颗数", Scope = FlowActionScope.Preflight, IsCondition = true)]
  public sealed class CheckChipCountAction : BaseAction
  {
      public override string Name => "检查测试颗数";
      public override Task ExecuteAsync(IProcessContext context, CancellationToken ct)
      {
          var data = context.GetData<ProductionPreflightData>();
          var plan = context.GetCommonSettings<ITestPlanSettings>();
          if (plan.ChipsPerBar < 1) data.Reject(context, "每根 Bar 测试颗数必须大于零。");
          else context.Log($"参与工位 {data.Stations.Count} 个，每 Bar {plan.ChipsPerBar} 颗。");
          return Task.CompletedTask;
      }
  }
  ```

### 3.5 `FlowEngine` 独立编排与运行示例

脱离 `BarChip` 流程画布直接使用通用引擎（`netstandard2.0`）：

```csharp
var process = new ProcessDefinition("物料测试流程")
    .WithCommonSettings(new MyCommonSettings { DeviceCode = "TEST-01" })
    .Add(new StationDefinition("电气测试工位")
        .WithSettings(new MyStationSettings { Channel = 1 })
        .Add(new LivTestAction(livTester))
        .Add(new SoaTestAction())
        .WithCompletion(new CleanupAction())); // 正常完成或 EndFlow 时执行一次

var runner = new ProcessRunner<MyProcessData>(process);
var task = runner.RunAsync(new MyProcessData { MaterialId = "M-001" });

runner.Control.Pause();  // 需 Action 内调 await context.WaitIfPausedAsync(ct)
runner.Control.Resume();
runner.Control.Stop();   // 取消 CancellationToken

var result = await task; // State: Completed / EndedEarly / Cancelled / Failed
```

---

## 第四章 BarChip 硬件租约、多设备协同、开关与 TCP 通信

在 BarChip 应用内部，所有工位测量的硬件访问必须通过 **租约仲裁机制（`IStationHardware` / `HardwareRuntimeService`）**，严禁在 Action 内自行 `new` 物理驱动或调用 `Open`/`Close`/`Dispose` 破坏共享长连接。本章完整覆盖工位 Action 租约编程、6 类设备协同调用、Action 外校准/诊断取设备、开关驱动接入以及通用 `TcpCommunication` 类库用法。

### 4.1 构造函数注入、双层定位与防死锁规则

#### 1. Action 构造函数注入规范
- Prism 容器（`FlowServiceRegistration`）以**瞬态（Transient）**生命周期解析每个节点 Action，推荐使用 C# 主构造函数注入 `IStationHardware`（工位设备）或 `IPreflightDevices`（预检只读设备）：
  `public sealed class MyAction(IStationHardware hardware) : BaseAction`
- **禁止定义多个公开构造函数**，避免 DI 容器解析歧义。
- **Action 不拥有物理连接所有权**：长连接由 `HardwareService` / `HardwareRuntimeService` 统一维护，Action 只在 `ExecuteAsync` 期间通过 `using var lease = ...` 临时借用独占租约。

#### 2. 两种设备定位层次与安全探测

| 设备类型 | 工位定位方式 | 必须配置（直接报错） | 安全探测（避免未绑直接抛异常） |
| --- | --- | --- | --- |
| **源表通道**（LD / EA / 前光 / 背光 / 发散角 / SOA） | 用途分配 `StationSourceAssignment` 绑定到某台源表和物理通道号（`1` 起） | `context.FindSource(StationSourceRole.LdOutput)` 或 `hardware.AcquireSourceChannelAsync(...)` | `context.TryFindSource(role)` 返回 `(string Key, int Channel)?` |
| **源表整机** | 按工位绑定 Key（如 `"smu1"`、`"smu2"`） | `hardware.AcquireSourceMeterAsync(context, key, token)` | `context.TryFindDevice(StationDeviceKinds.SourceMeter, key)` |
| **光谱仪** | 按工位绑定 Key（如 `"osa1"`），单台时可省略 Key | `hardware.AcquireSpectrometerAsync(context, key, token)` | `context.TryFindDevice(StationDeviceKinds.Spectrometer)` |
| **数字万用表** | 按工位绑定 Key（DMM7512 双模块各占一个 Key） | `hardware.AcquireDevicesAsync(...)` → `lease.GetDigitalMultimeter(key)` | `context.TryFindDevice(StationDeviceKinds.DigitalMultimeter)` |
| **运动控制器** | 按工位绑定 Key（如 `"motion1"`） | `hardware.AcquireMotionControllerAsync(context, key, token)` | `context.TryFindDevice(StationDeviceKinds.MotionController)` |
| **光开关 / 电开关** | 按工位绑定 Key（可带 `OpticalPort` / `ElectricalRoute`） | `AcquireOpticalSwitchAsync` / `AcquireElectricalSwitchAsync` | `context.TryFindDevice(StationDeviceKinds.OpticalSwitch)` |

- **生产模式（`FlowActionAvailability.Production`）**：直接用 `FindSource` / `AcquireAsync` 在缺少配置或未连接时立即抛出明确中文异常，防止未接实机误跑出假数据。
- **演示 / 联调模式（`FlowActionAvailability.Demonstration`）**：先用 `TryFindSource` / `TryFindDevice` 探测，若未绑定则记录包含推荐 `Role` 与示例 `Key` 的日志并走模拟分支，同时保留实机私有实现方法便于现场直接切换。

#### 3. 租约并发与防死锁黄金法则
1. **一次申齐，严禁嵌套**：同一 `ExecuteAsync` 若需源表、光谱仪、光开关、万用表等多台设备，必须合并在**同一次** `hardware.AcquireAsync(context, requests, cancellationToken)` 中提交；持有 `lease1` 时再次申请会被 `HardwareRuntimeService` 拦截报错（`"同一 Action 上下文不能嵌套或并发申请设备"`）。
2. **用完即放，必须 `using`**：始终使用 `using var lease = ...`，确保异常或取消时立刻归还租约。
3. **Key 去重且同 Role 量程唯一**：同一台双通道源表承担多个用途（如通道 1 LD、通道 2 EA）时，只向 `requests` 提交一条该 `Key` 的 `StationDeviceRequest`，并用 `TryToRangeRequest` 将各自量程合并进 `Ranges`；若同一 `SourceRangeRole` 对应不同档位，应拆分为两个前后相继的租约步骤。
4. **响应暂停、取消与安全关断**：申请前调 `await context.WaitIfPausedAsync(cancellationToken)`；循环中检查 `cancellationToken.ThrowIfCancellationRequested()` 和 `context.IsEndRequested`；手动 `EnableOutput` 时务必放进 `try / finally` 确认关断，优先使用 `SourceMeterMeasurements.Measure`、`WithDcOutputAsync` 或 `RunSweep`。

---

### 4.2 六大类工位设备完整租约与多设备协同示例

#### A. 单用途源表通道：安全加电测 Vf

```csharp
using BarChip.Flow.Extensions;
using BarChip.Flow.Measurements;
using BarChip.Hardware.Abstractions;
using FlowEngine;
using Instrument.Models;

public sealed class MeasureVfExampleAction(IStationHardware hardware) : BaseAction
{
    public override string Name => "测 Vf 示例";

    public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        await context.WaitIfPausedAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        if (context.TryFindSource(StationSourceRole.LdOutput) is not var (key, channelNo))
        {
            context.Log("当前工位未配置 LdOutput 源表用途（示例推荐绑定 Key=smu1, Channel=1）。", FlowLogLevel.Warning);
            return;
        }

        // 按用途取得单通道租约（内部对整台物理源表加独占锁）
        using var lease = await hardware.AcquireSourceChannelAsync(context, StationSourceRole.LdOutput, cancellationToken);
        var channel = lease.Device;

        // 测试条件为 mA，驱动接口统一使用 SI 单位 A / V
        var reading = SourceMeterMeasurements.Measure(
            channel,
            level: 0.050, // 50 mA
            new SmuSourceSettings(SourceMode.Current, ComplianceLimit: 5.0) { SenseMode = SmuSenseMode.FourWire },
            new SmuMeasurementSettings { Nplc = 1.0, Delay = TimeSpan.FromMilliseconds(2) },
            cancellationToken);

        context.Log($"通道 {key}#{channelNo}({channel.Name}) 实测 Vf = {reading.VoltageVolts:F4} V");
    }
}
```

#### B. 双通道同机源表多用途合并去重 + 冻结档位校验

```csharp
var ld = context.TryFindSource(StationSourceRole.LdOutput) ?? ("smu1", 1);
var ea = context.TryFindSource(StationSourceRole.EaOutput);

var rangesForKey = new Dictionary<string, List<SourceRangeRequest>>(StringComparer.Ordinal);
void AppendRange(string deviceKey, SourceRangeRequest? req)
{
    if (req is null) return;
    if (!rangesForKey.TryGetValue(deviceKey, out var list)) rangesForKey[deviceKey] = list = [];
    if (list.All(x => x.Role != req.Role)) list.Add(req);
}

AppendRange(ld.Key, livCondition.CurrentRange.TryToRangeRequest(SourceRangeRole.Current));
AppendRange(ld.Key, livCondition.VoltageRange.TryToRangeRequest(SourceRangeRole.Voltage));

var requests = new[] { ld.Key, ea?.Key }
    .OfType<string>()
    .Distinct(StringComparer.Ordinal)
    .Select(k => new StationDeviceRequest(StationDeviceKinds.SourceMeter, k)
    {
        Ranges = rangesForKey.TryGetValue(k, out var r) ? r.ToArray() : []
    })
    .ToArray();

using var lease = await hardware.AcquireAsync(context, requests, cancellationToken);
var ldSweep = lease.GetSourceChannel<ISmuSweepChannel>(context, StationSourceRole.LdOutput);
// StationHardwareService 会自动校验 Ranges 对应的档位均已在系统硬件页标记 Verified=true
```

#### C. 源表 + 光谱仪 + 光开关原子协同采集（`WithDcOutputAsync`）

```csharp
var (ldKey, ldCh) = context.TryFindSource(StationSourceRole.LdOutput) ?? ("smu1", 1);
var osaKey = context.TryFindDevice(StationDeviceKinds.Spectrometer)?.Key ?? "osa1";
var oswBinding = context.TryFindDevice(StationDeviceKinds.OpticalSwitch);

var requests = new List<StationDeviceRequest>
{
    new(StationDeviceKinds.SourceMeter, ldKey),
    new(StationDeviceKinds.Spectrometer, osaKey)
};
if (oswBinding is not null) requests.Add(new(StationDeviceKinds.OpticalSwitch, oswBinding.Key));

await context.WaitIfPausedAsync(cancellationToken);
using var devices = await hardware.AcquireAsync(context, requests, cancellationToken);
var ldChannel = devices.GetSourceMeter(ldKey).Channel(ldCh) as IDcSourceChannel
    ?? throw new NotSupportedException("通道不支持直流输出。");
var osa = devices.GetSpectrometer(osaKey);

// 如绑有光开关，先切换光路端口（也可结合电开关先确认源表关断再切回路）
if (oswBinding?.OpticalPort is { } port)
    await devices.GetOpticalSwitch(oswBinding.Key).SelectPortAsync(port, cancellationToken);

// 在保持 LD 恒流输出期间执行光谱扫频；正常完成或异常取消时自动确认关断 LD
var measurement = await SourceMeterMeasurements.WithDcOutputAsync(
    ldChannel,
    level: 0.080,
    new SmuSourceSettings(SourceMode.Current, 5.0),
    async ct =>
    {
        await osa.InitializeAsync(new CommandOptions { CancellationToken = ct });
        return await osa.SweepAsync(new SpectrumSweepSettings
        {
            CenterWavelengthNm = 1310,
            SpanNm = 20,
            ResolutionNm = 0.05
        }, new CommandOptions { CancellationToken = ct });
    },
    cancellationToken);
```

> 若工序仅需同时申请源表、光开关和电开关做直流点测：按同一思路把 `OpticalSwitch` 和 `ElectricalSwitch` 加入 `requests`，在同一个 `using var devices` 内依次 `SelectPortAsync` → `SelectRouteAsync` → `SourceMeterMeasurements.Measure`，若需恢复默认电路则先关断源表再切换。

#### D. 源表 + 数字万用表（DMM6500 / DMM7512）硬件边沿同步扫描

```csharp
var (smuKey, _) = context.TryFindSource(StationSourceRole.LdOutput) ?? ("smu1", 1);
var dmmKey = context.TryFindDevice(StationDeviceKinds.DigitalMultimeter)?.Key ?? "dmm1";

using var lease = await hardware.AcquireAsync(context,
[
    new StationDeviceRequest(StationDeviceKinds.SourceMeter, smuKey),
    new StationDeviceRequest(StationDeviceKinds.DigitalMultimeter, dmmKey)
], cancellationToken);

var sweepChannel = lease.GetSourceChannel<ISmuSweepChannel>(context, StationSourceRole.LdOutput);
var digitizer = lease.GetDigitalMultimeter(dmmKey) as ITriggeredDigitizer
    ?? throw new InvalidOperationException($"万用表 {dmmKey} 不支持外部触发数字化采集。");

// 源表每步发出低电平同步脉冲，DMM 收到外部边沿后同步采点
var syncResult = SynchronizedSmuMeasurements.RunSweep(
    sweepChannel,
    sweepSettings,
    digitizer,
    dmmSettings,
    new CommandOptions { Timeout = TimeSpan.FromSeconds(30), CancellationToken = cancellationToken });
```

- **DMM7512 双模块机箱**：在硬件页添加一台并填两个 IP，工位中分别为模块 1（如电压）与模块 2（如电流）绑定两个 Key；在**同一次** `AcquireAsync` 中一并申请 `smuKey` + `"dmm_v"` + `"dmm_i"`，随后调用：
  ```csharp
  var (first, second) = SynchronizedSmuMeasurements.RunSweep(
      sweepChannel, sweepSettings,
      (module1, voltageAcquisition),
      (module2, currentAcquisition),
      new CommandOptions { Timeout = captureTimeout, CancellationToken = cancellationToken });
  ```
  两个模块均进入等待外部触发后源表才开始步进，返回结果共享源表测点并各自保留独立样本、每点样本数与模块本机相对时间。2601B-PULSE 快扫场景将通道换为 `ISmuFastPulseChannel` + `SmuFastPulseSettings` 调用 `RunFastPulseSweep`（同样支持双模块重载）。
- **两台 2601B + DMM6500 TSP-Link 协同设计**：参见内置示例 [KeithleyDualSourceSyncDemoAction.cs](BarChip.Flow/Actions/KeithleyDualSourceSyncDemoAction.cs)。两台 2601B 通过 TSP-Link 逐点更新，主表等待主从稳定后向 DMM6500 `EXT TRIG IN` 发送下降沿触发；实机化时一次申请三台仪表，并将输出关断与触发恢复放在 `finally` 路径。

#### E. 运动控制器与电开关

```csharp
// 运动控制器（返回 borrowed ITcpCommunicationClient，严禁在 Action 内 Dispose 底层共享连接）
using var motionLease = await hardware.AcquireMotionControllerAsync(context, "motion1", cancellationToken);
ITcpCommunicationClient motion = motionLease.Device;
// var resp = await motion.SendAndWaitAsync<MoveRequest, MoveResponse>(req, TimeSpan.FromSeconds(5), cancellationToken);

// 电开关（按工位绑定自动读取 ElectricalRoute）
var esw = context.TryFindDevice(StationDeviceKinds.ElectricalSwitch)
    ?? throw new InvalidOperationException("请绑定电开关。");
using var eswLease = await hardware.AcquireElectricalSwitchAsync(context, esw.Key, cancellationToken);
await eswLease.Device.SelectRouteAsync(esw.ElectricalRoute ?? "CH1", cancellationToken);
```

#### F. 内置 10 个示例业务 Action 源码对照

| Action 类 | 稳定 ID | 涉及硬件设备 | 读取的系统/工位参数 | 源码位置 |
| --- | --- | --- | --- | --- |
| `LivScanAction` | `builtin.liv` | `LdOutput`、`Front/BackMeasurement`、`Ea/SoaOutput`、可选 DMM | `LivCondition`、`CommonTestSettings`（LIV 前恒流检查）、`MachineTestSettings`（`LineFrequencyHz`）、`Calibration` | [LivScanAction.cs](BarChip.Flow/Actions/LivScanAction.cs) |
| `IrVrAction` | `builtin.irvr` | `LdOutput`（或 `"smu1"`） | `IrVrCondition`、`CommonTestSettings`（电压上下限）、`MachineTestSettings` | [IrVrAction.cs](BarChip.Flow/Actions/IrVrAction.cs) |
| `OsaScanAction` | `builtin.osa` | `LdOutput`、`Spectrometer`（`"osa1"`）、可选 `OpticalSwitch` | `SpectralCondition`、`SpectralPointCondition`、上游 `LivResults.Ith` | [OsaScanAction.cs](BarChip.Flow/Actions/OsaScanAction.cs) |
| `EaScanAction` | `builtin.ea` | `EaOutput`、`LdOutput`、`SoaOutput`、`FrontMeasurement`/DMM | `EaCondition`、`Calibration`、`MachineTestSettings` | [EaScanAction.cs](BarChip.Flow/Actions/EaScanAction.cs) |
| `SoaScanAction` | `soa.built-in` | `SoaOutput`、`LdOutput`、`EaOutput`、`FrontMeasurement` | `SoaCondition`、`MachineTestSettings` | [SoaScanAction.cs](BarChip.Flow/Actions/SoaScanAction.cs) |
| `DivergenceAngleAction` | `divergence-angle` | `LdOutput`、`DivergenceMeasurement`、`MotionController`（`"motion1"`） | `DivergenceCondition`、上游 `LivResults.Ith` | [DivergenceAngleAction.cs](BarChip.Flow/Actions/DivergenceAngleAction.cs) |
| `CalculateAction` | `calc-action` | 无硬件（纯计算） | `CommonTestSettings`、`Calibration`、`PointPlan`（`VfPoint` 线性补偿）、上游点集 | [CalculateAction.cs](BarChip.Flow/Actions/CalculateAction.cs) |
| `MonitorAction` | `builtin.monitor` | `MotionController`（`"motion1"`） | `CommonTestSettings`（Chip 尺寸、首颗偏移、NG 打点）、`MachineTestSettings`、`OperationRunData` | [MonitorAction.cs](BarChip.Flow/Actions/MonitorAction.cs) |
| `SourceDataExportAction` | `builtin.csv-sourceData` | 无硬件（文件/图片导出） | `OperationRunData`、`ITestPlanSettings`、`IMachineTestConfiguration`、`ChartImageTargets` | [SourceDataExportAction.cs](BarChip.Flow/Actions/SourceDataExportAction.cs) |
| `UploadMesAction` | `builtin.upload.mes` | 无硬件（MES 报文组装） | `OperationRunData`、`ResultItem`（`Passed`/`Rank`/`NgCode`）、`MachineTestSettings`（条码规则） | [UploadMesAction.cs](BarChip.Flow/Actions/UploadMesAction.cs) |

---

### 4.3 Action 外（ViewModel / 校准 / 整线服务）获取硬件设备

#### 1. 在 ViewModel / 诊断服务中按实体 GUID 临时租用
注入 `HardwareService`，生产与诊断共用同一套 `HardwareRuntimeService` 互斥队列：

```csharp
// 1. 查询在线状态与本机资源发现
var runtime = hardwareService.GetRuntime(deviceId); // Status, IsInUse, Message
bool connected = hardwareService.DeviceRuntime.GetConnectionState(deviceId) == HardwareConnectionState.Connected;
IReadOnlyList<string> comPorts = HardwareService.GetSerialPorts();
bool visaOk = HardwareService.TryGetUsbVisaResources(out var usbResources, out var visaError);

// 2. 在 UI Dispatcher 安全读取 HardwareInfo 并转为不可变描述 HardwareDevice
var device = await hardwareService.OnUiAsync(async () =>
{
    await hardwareService.InitializeAsync();
    cancellationToken.ThrowIfCancellationRequested();
    var info = hardwareService.Devices.SingleOrDefault(d => d.Id == deviceId)
        ?? throw new InvalidOperationException("找不到指定硬件设备。");
    return HardwareService.Describe(info);
});

// 3. 使用独立 owner 对象向 DeviceRuntime 申请独占租约（支持传入多台设备合并租用）
var owner = new object();
var requested = new Dictionary<string, HardwareDevice> { ["diagnostic-smu"] = device };
using var lease = await hardwareService.DeviceRuntime.AcquireAsync(owner, requested, cancellationToken);

var smu = lease.GetSourceMeter("diagnostic-smu");
var reading = SourceMeterMeasurements.Measure(
    smu.Channel(channelNumber),
    targetAmps,
    sourceSettings,
    cancellationToken: cancellationToken);
```

#### 2. 工位温控器与整线物料搬运接口绑定
- **工位温控器（`TemperatureCalibrationService`）**：实现 [ITemperatureCalibrationController.cs](BarChip.Hardware.Abstractions/ITemperatureCalibrationController.cs)（提供 `IsConnected`、`MinimumSetpoint / MaximumSetpoint / SetpointResolution`、`ReadAsync`、`SetSetpointAsync`、`SetOutputAsync`），宿主启动或初始化时调用 `temperatureService.Bind(stationId, controller)`；业务页（如 [CalibrationViewModel.cs](BarChip.View/ViewModels/CalibrationViewModel.cs)）及预检服务 [TemperatureCalibrationService.cs](BarChip.View/Services/Devices/TemperatureCalibrationService.cs) 通过 `GetController(stationId)` 访问。
- **整线物料搬运（`LineMaterialService`）**：实现 [ILineMaterialController.cs](BarChip.Hardware.Abstractions/ILineMaterialController.cs)（提供 `PrepareAsync`、`WaitCanReceiveAsync`、`LoadAsync`、`TransferAsync`、`UnloadAsync`；注意 `TransferAsync` 中源位置腾空应立即触发释放回调，目标处实际到位再完成 Task），通过 `lineMaterialService.Bind(controller)` 登记供整线调度器调用。

---

### 4.4 开关设备（`BarChip.Switches`）接入与使用全指南

适用于工位通过 TCP 网口或 COM 串口直接控制的光开关和电开关。`HardwareModelCatalog.BuiltIn` 会在启动时扫描 `BarChip.Switches` 程序集生成界面型号清单。

#### 1. 接入新型号的 5 个步骤
1. 在 `BarChip.Switches` 中新增驱动类，实现 `IOpticalSwitch` 或 `IElectricalSwitch`，继承 `BarChip.Hardware.Core.Implements.InstrumentBase` 复用文本命令、查询、总超时与会话锁。
2. 提供公共构造函数 `驱动类名(InstrumentOption options)`，运行服务会把已打开会话交给驱动（构造时仅保存参数，业务指令放在切换方法中执行）。
3. 在 `SelectPortAsync` / `SelectRouteAsync` 中校验参数、发命令、核对回读及等待稳定时间；失败时抛异常，阻止继续采集。文本协议可重写 `CommandTerminator`、`ResponseTerminator`、`CommandEncoding`；二进制协议使用基类 `Communication` 读写字节。
4. 在类上启用 `[HardwareModel("vendor.optical-model", "厂商光开关型号", SupportedConnectionModes = ...)]`，按实测声明 `Tcp`、`Serial` 或两者。
5. 重新编译并启动，核对硬件页型号列表与启动日志型号诊断。

```csharp
using BarChip.Hardware.Core.Implements;
using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using BarChip.Switches.Interfaces;

namespace BarChip.Switches;

// [HardwareModel("vendor.optical-model", "厂商光开关型号",
//     SupportedConnectionModes = new[] { InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial })]
public sealed class VendorOpticalSwitch(InstrumentOption options)
    : InstrumentBase(options), IOpticalSwitch
{
    public Task SelectPortAsync(int port, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // 按手册实现端口校验、命令、响应解析和稳定状态确认。
        throw new NotImplementedException();
    }
}
```

> 电开关实现 `IElectricalSwitch.SelectRouteAsync(string route, CancellationToken cancellationToken)`（例如 `"LD_A"` 映射到实际继电器通道）；若只是在已有型号上增加接线回路名称，直接维护回路映射与工位配置即可。

#### 2. 硬件添加、工位端口/回路绑定与 C# 脚本调用
1. **系统设置 → 硬件配置 → 添加设备**：选择 **光开关** 或 **电开关**、具体型号与通信参数（网口填 IP/TCP 端口/超时；串口填 COM/波特率/数据位/停止位/校验/流控/超时），每台实物仅登记一次。
2. **工位配置 → 工位设置**：选择已保存设备，卡片生成流程标识（如 `opticalSwitch1`、`electricalSwitch1`），按工位录入 **光路端口** 或 **电路回路** 后点击 **保存全部**（动态端口场景可留空由测试条件或参数传入）。
3. **在 C# 脚本节点中切换光路与电路**：

```csharp
// 光开关脚本（自动读取当前工位绑定的 OpticalPort）
var station = Context.GetStationSettings<IStationHardwareBindings>();
var port = station.DeviceBindings
    .SingleOrDefault(binding => binding.Key == "opticalSwitch1")?.OpticalPort
    ?? throw new InvalidOperationException("当前工位未填写光路端口。");

using (var devices = await Hardware.AcquireAsync(Context, new[]
{
    new StationDeviceRequest(StationDeviceKinds.OpticalSwitch, "opticalSwitch1")
}, CancellationToken))
{
    await devices.GetOpticalSwitch("opticalSwitch1").SelectPortAsync(port, CancellationToken);
}
```

```csharp
// 电开关脚本（自动读取当前工位绑定的 ElectricalRoute）
var station = Context.GetStationSettings<IStationHardwareBindings>();
var route = station.DeviceBindings
    .SingleOrDefault(binding => binding.Key == "electricalSwitch1")?.ElectricalRoute
    ?? throw new InvalidOperationException("当前工位未填写电路回路。");

using (var devices = await Hardware.AcquireAsync(Context, new[]
{
    new StationDeviceRequest(StationDeviceKinds.ElectricalSwitch, "electricalSwitch1")
}, CancellationToken))
{
    await devices.GetElectricalSwitch("electricalSwitch1").SelectRouteAsync(route, CancellationToken);
}
```

> 要求关闭源表输出后才允许切换的电路，必须在**同一次** `AcquireAsync` 请求中同时申请源表与开关，先核对关断再切换；正式采集（如切换光路后采光谱）也必须在同一次 `using` 作用域内同时申请开关与仪表。

#### 3. 开关现场排查清单
- **型号列表为空**：核对驱动程序集是否被 `HardwareModelCatalog` 扫描、能力接口（`IOpticalSwitch` / `IElectricalSwitch`）、`[HardwareModel]` 特性、公共 `InstrumentOption` 构造函数及启动日志。
- **连接选项不符**：核对 `[HardwareModel]` 的 `SupportedConnectionModes`，串口逐项核对参数，TCP 核对控制端口。
- **流程找不到设备**：核对工位设备类别、流程标识 Key 大小写及实体设备连接状态。
- **能连接但切换失败**：核对帧结束符、命令编码、端口/回路映射与回读确认逻辑。

---

### 4.5 通用 TCP 通信库（`TcpCommunication`）编程指南

`TcpCommunication`（目标框架 `netstandard2.0`）是面向严格 FIFO 请求/响应模式的通用 TCP/IP 客户端；在 BarChip 中，运动控制器通过 `lease.GetMotionController(key)` 暴露为 `ITcpCommunicationClient`（也可在独立工具中直接实例化 `TcpCommunicationClient`）。

#### 1. 协议约定与严格 FIFO
- 每帧数据格式固定为：`4 字节大端长度 + UTF-8 JSON`。
- 请求帧与响应帧**仅包含** `TRequest` / `TResponse` 序列化后的 JSON，不包含 `TaskId`、`MessageId` 等包装头（`TaskId` 只保存在客户端本地用于队列索引与跨模块取结果）。
- 单连接严格 FIFO：上一条请求收到响应后才发送下一条请求，服务端只需按请求到达顺序依次回包。

#### 2. 独立初始化、发送、异步取结果与 AOP 拦截器

```csharp
using TcpCommunication;

// 1. 自定义业务请求与响应模型
public sealed class ReadStatusRequest
{
    public int DeviceId { get; set; }
}

public sealed class ReadStatusResponse
{
    public bool IsReady { get; set; }
}

// 2. 可选 AOP 拦截器（日志 / 耗时 / 异常审计）
var logInterceptor = new DelegateTcpInterceptor(async (context, next) =>
{
    Console.WriteLine($"开始发送任务: {context.TaskId}");
    await next(context);
    Console.WriteLine($"是否已发送: {context.IsSent}");
});

// 3. 创建并连接客户端
using var client = new TcpCommunicationClient(
    "192.168.1.10",
    9000,
    new TcpCommunicationOptions
    {
        DefaultTimeout = TimeSpan.FromSeconds(10),
        ReconnectAttempts = 3,
        ReconnectDelay = TimeSpan.FromSeconds(1)
    },
    interceptors: new[] { logInterceptor });

await client.ConnectAsync();

// 4. 方式 A：同步语义发送并等待结果
ReadStatusResponse syncResp = await client.SendAndWaitAsync<ReadStatusRequest, ReadStatusResponse>(
    new ReadStatusRequest { DeviceId = 1 },
    timeout: TimeSpan.FromSeconds(5),
    cancellationToken: cancellationToken);

// 5. 方式 B：先投递排队拿 TaskId，稍后在其他位置取回响应
// （注：WaitResponseAsync 传入的 cancellationToken 仅停止等待，不取消已提交请求）
Guid taskId = await client.SendWithoutWaitingAsync<ReadStatusRequest, ReadStatusResponse>(
    new ReadStatusRequest { DeviceId = 1 },
    timeout: TimeSpan.FromSeconds(5),
    cancellationToken: cancellationToken);

ReadStatusResponse asyncResp = await client.WaitResponseAsync<ReadStatusResponse>(taskId);
```

#### 3. 取消、超时与重连行为规则
- **排队中被取消**：任务尚未发出时直接取消，不会发送给服务端。
- **已发送后被取消**：本地任务立即抛出取消异常，客户端后台仍读取并丢弃该响应，以维持连接 FIFO 帧对齐。
- **超时**：客户端关闭当前连接，当前请求以 `TimeoutException` 结束，随后按配置尝试自动重连。
- **物理断开**：当前在途请求以 `TcpConnectionClosedException` 结束（**不自动重发**，交由上层业务决定重试策略）；重连成功后，排队中未发出的后续请求继续执行；重连耗尽后其余请求全部以连接异常结束。
- **租约借用提示**：在 BarChip Action 内通过 `lease.GetMotionController(key)` 获取的是 `BorrowedMotionClient`，**禁止调用 `Dispose()`**；仅在脱离租约独立创建 `new TcpCommunicationClient(...)` 时负责释放。

---

## 第五章 Instrument 源表与数字万用表完整编程手册

本章完整覆盖 `Instrument` 类库（SMU 源表与 DMM 数字万用表）在**独立外部程序**与 **`BarChip` 集成系统**中的全套编程接口，包括依赖边界、8 款内置型号对照、连接配置与 `5030` DST / VISA 细节、全部枚举与数据模型、工厂类、通道与万用表接口、安全测量扩展方法、关断安全状态机、**9 大实战代码案例**、新型号 `[HardwareModel]` 扩展骨架以及常见问题排查。

### 5.1 类库定位、架构分层与内置型号总览

#### 1. 独立引用与依赖边界
`Instrument` 基于 `BarChip.Hardware.Core`（目标框架 `net6.0`），物理收发、事务锁与协议完全解耦：
- **纯网口（TCP Socket）或 COM 串口用户**：仅需引用 `Instrument.dll` + `BarChip.Hardware.Core.dll`（无需安装 NI-VISA）。
- **GPIB / VXI-11 / USB-TMC 用户**：按需额外引用 `BarChip.Hardware.Visa.dll`（基于 `IviFoundation.Visa` 与 `NationalInstruments.Visa`）。
- **自定义传输 / 单元测试用户**：通过 `CustomCommunicationOption` 注入自实现的 `ICommunication`。

```mermaid
flowchart TD
    Caller["外部独立程序 / BarChip Action 与脚本"]
    Factories["SourceMeterFactory / DigitalMultimeterFactory（创建 & *IDN? 自动探测）"]
    Ext["SourceMeterExtensions / DigitalMultimeterExtensions（安全加电关断测量 & 异步包装）"]
    Smu["ISourceMeter -> SourceMeter -> 具体型号（Keithley2601B/2602B/2601BPulse, Pss13041~43）"]
    Channels["通道能力接口：IDcSourceChannel / ISmuPointMeasurementChannel / IPulsedSourceChannel / ISmuSweepChannel / ISmuFastPulseChannel"]
    Dmm["IDigitalMultimeter / ITriggeredDigitizer -> KeithleyDmm6500 / KeithleyDmm7512Module / KeithleyDmm7512"]
    Core["BarChip.Hardware.Core（InstrumentBase / ICommunication / LanOption / SerialOption / CustomCommunicationOption）"]
    Visa["BarChip.Hardware.Visa（可选扩展：VisaOption / VisaCommunication）"]

    Caller --> Factories
    Caller --> Ext
    Ext --> Smu
    Ext --> Dmm
    Factories --> Smu
    Factories --> Dmm
    Smu --> Channels
    Smu --> Core
    Dmm --> Core
    Core --> Visa
```

> 生命周期所有权说明：独立使用工厂或 `new` 创建的驱动拥有物理连接，调用方负责 `OpenAsync()` 与 `DisposeAsync()`；在 BarChip 中由 `HardwareRuntimeService` 拥有长连接，Action 只通过 `IStationHardware` 借用连接（构造函数只保存配置，不主动打开端口或发指令）。

#### 2. 内置源表（SMU）型号一览

| 型号 | 枚举 (`SourceMeterModel`) | 驱动类 | 稳定 ID | 物理通道数 | 支持连接方式 | 通道源测能力 |
| --- | --- | --- | --- | --- | --- | --- |
| Keithley 2601B | `Keithley2601B` | `Keithley2601B` | `keithley.2601b` | 1 (`a`/`smua`) | `Tcp`、`Serial`、`Gpib`、`Vxi11`、`UsbTmc` | DC、点测、常规脉冲、扫描 |
| Keithley 2602B | `Keithley2602B` | `Keithley2602B` | `keithley.2602b` | 2 (`a`/`smua`, `b`/`smub`) | `Tcp`、`Serial`、`Gpib`、`Vxi11`、`UsbTmc` | DC、点测、常规脉冲、扫描 |
| Keithley 2601B-PULSE | `Keithley2601BPulse` | `Keithley2601BPulse` | `keithley.2601b-pulse` | 1 (`a`/`smua`) | `Tcp`、`Serial`、`Gpib`、`Vxi11`、`UsbTmc` | 含 2601B 全部能力 + **专用快沿电流脉冲 (`ISmuFastPulseChannel`)** |
| 普赛斯 SM13041 | `Pss13041` | `Pss13041` | `pss.13041` | 4 (`1`~`4`) | `Tcp`、`Serial` | 最大脉冲电流 500 mA；当前公开通道身份与 `Execute`/`Query` |
| 普赛斯 SM13042 | `Pss13042` | `Pss13042` | `pss.13042` | 4 (`1`~`4`) | `Tcp`、`Serial` | 最大脉冲电流 1 A；当前公开通道身份与 `Execute`/`Query` |
| 普赛斯 SM13043 | `Pss13043` | `Pss13043` | `pss.13043` | 4 (`1`~`4`) | `Tcp`、`Serial` | 最大脉冲电流 5 A；当前公开通道身份与 `Execute`/`Query` |

#### 3. 内置数字万用表（DMM）型号一览

| 型号 | 枚举 (`DigitalMultimeterModel`) | 驱动类 | 稳定 ID | 支持连接方式 | 关键特性 |
| --- | --- | --- | --- | --- | --- |
| Keithley DMM6500 | `KeithleyDmm6500` | `KeithleyDmm6500` | `keithley.dmm6500` | `Tcp`、`Gpib`、`Vxi11`、`UsbTmc` | 6½ 位直流测量 + 最高 1 MS/s 外部触发数字化采集（`EXT TRIG` 或数字 I/O 1–6） |
| Keithley DMM7512 | `KeithleyDmm7512` | `KeithleyDmm7512Module`（单模块）<br>`KeithleyDmm7512`（双模块宿主） | `keithley.dmm7512` | `Tcp`、`Vxi11` | 同机箱双独立 IP 模块，最高电流量程 **3 A**；出厂默认 TSP，接入本驱动前需在网页面板切至 SCPI |

---

### 5.2 连接配置、传输细节与通信事务边界

#### 1. 六种连接配置方式

| 接口类型 (`InstrumentConnectionMode`) | 配置类型与常用写法 | 说明 |
| --- | --- | --- |
| `Tcp` | `new LanOption { IpAddress = "192.168.1.10", Port = 5025, DeadSocketTerminationPort = 5030, Timeout = 3000 }` | Keithley 2600B 常规端口 `5025`；`SourceMeterFactory.CreateTcp` 自动启用 `5030` DST 端口触发释放僵死 Socket |
| `Serial` | `new SerialOption { PortName = "COM1", BaudRate = 9600, DataBits = 8, Parity = Parity.None, StopBits = StopBits.One, Handshake = Handshake.None }` | 默认 9600/8N1 无流控；支持 RTS/CTS 时设为 `Handshake.RequestToSend` |
| `Gpib` | `VisaOption.FromGpib(address: 26, board: 0, timeoutMs: 3000)` | 需引用 `BarChip.Hardware.Visa` 并安装 VISA 运行时 |
| `Vxi11` | `VisaOption.FromVxi11("192.168.1.10", instrumentName: "inst0", timeoutMs: 3000)` | 需引用 `BarChip.Hardware.Visa` 并安装 VISA 运行时 |
| `UsbTmc` | `VisaOption.FromUsb("0x05E6", "0x2601", "1234567", timeoutMs: 3000)` | Keithley 后面板 USB-B；支持 `VisaResourceDiscovery.FindUsbTmcResources()` 枚举 |
| 自定义传输 | `new CustomCommunicationOption(mode, () => new MyComm(), timeout: 3000)` | 注入自研传输、第三方 VISA 或测试替身 |

> `Timeout` 默认 3000 ms（单次完整交换总预算）；`ConnectTimeout` 单独控制建连超时，未设置时沿用 `Timeout`。`CommandOptions`（`Timeout`、`CancellationToken`、`MaxResponseBytes` 默认 16 MiB）与 `InstrumentTraceEvent` 语义详见 [第六章第 6.2 节](#第六章-spectrometer-光谱仪完整编程手册)。

#### 2. PSS 13041 TCP / COM 直连与 VISA / 原始 `Transaction` 示例

```csharp
using System.IO.Ports;
using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Visa;
using Instrument.Implements;

// 1) PSS 13041 TCP 直连与原始命令调试
using var pssTcp = new Pss13041(new LanOption
{
    IpAddress = "192.168.1.100",
    Port = 5025, // 改为设备实际控制端口
    Timeout = 3000,
    ConnectTimeout = 5000
});
pssTcp.Open();
pssTcp.Execute(":OUTP1 ON");
string idn = pssTcp.Query("*IDN?", new CommandOptions { Timeout = TimeSpan.FromSeconds(5) });

// 2) PSS 13041 COM 串口直连
using var pssCom = new Pss13041(new SerialOption
{
    PortName = "COM1",
    BaudRate = 9600,
    DataBits = 8,
    Parity = Parity.None,
    StopBits = StopBits.One,
    Handshake = Handshake.None,
    Timeout = 3000
});
pssCom.Open();

// 3) Keithley 2602B GPIB / USB-TMC 直连与硬件 Clear
using var usbSmu = new Keithley2602B(VisaOption.FromUsb("0x05E6", "0x2602", "1234567"));
usbSmu.Open();
await usbSmu.InitializeAsync(); // Keithley2600BSourceMeterBase 自动下发 localnode.prompts = 0 / showerrors = 0
if (usbSmu.SupportsDeviceClear)
    await usbSmu.ClearDeviceAsync(); // 执行硬件带外 viClear
```

#### 3. 分层职责与原生事务规则

| 层级 | 职责 |
| --- | --- |
| `ICommunication` / TCP、Serial、VISA | 连接与字节读写，发布真实连接状态；不提供文本 Query |
| `InstrumentBase` | ASCII/LF 编码、响应边界、事务互斥、总超时和取消控制 |
| 具体仪器及通道 | 设备协议、SI 单位换算、缓冲区与状态核对 |
| 流程层 (`BarChip.Flow`) | 暗电流、LIV、OSA、发散角等业务组合 |

- `Execute` 只发送，`Query` 在同一事务内发一行收一行，`Read` 读取下一行。多步配置+多行读回必须在驱动内包在 `Transaction(() => { Execute(...); return QueryLines(..., 2); }, options);` 中原子执行（嵌套复用外层剩余预算）。
- 已写出查询后的超时、取消、断线、响应超长或不完整帧会导致会话进入 `Faulted` 并关闭底层连接，需由连接所有者重建会话；尚在锁队列中未开始 I/O 的取消/超时不会破坏连接。

---

### 5.3 枚举、能力自描述与数据模型全参考

#### 1. 核心枚举（`Instrument.Interfaces` & `Instrument.Models`）

| 枚举名 | 成员 | 说明 |
| --- | --- | --- |
| `SourceMeterModel` | `Keithley2601B`、`Keithley2602B`、`Keithley2601BPulse`、`Pss13041`、`Pss13042`、`Pss13043` | 内置源表型号标识 |
| `DigitalMultimeterModel` | `KeithleyDmm6500`、`KeithleyDmm7512` | 内置数字万用表型号标识 |
| `SourceMode` | `Voltage`、`Current` | 源表输出模式（恒压源 / 恒流源） |
| `SmuSenseMode` | `TwoWire`、`FourWire` | 感测接线方式（两线本地感测 / 四线远端 Kelvin 感测） |
| `MeasurementFunction` | `Voltage`、`Current`、`Resistance`、`FourWireResistance` | DMM 测量功能 |
| `OutputState` | `Disabled` (0)、`Enabled` (1) | 通道输出状态 |

#### 2. 能力自描述模型（`SourceMeterCapabilities` & `DigitalMultimeterCapabilities`）

- **`SourceMeterCapabilities`**：`Model`、`ModelId`、`DisplayName`、`PhysicalChannelCount`、`SupportedConnectionModes`、`SupportsDcSource`、`SupportsPointMeasurement`、`SupportsPulseOutput`、`SupportsSweep`、`SupportsFastPulseSweep`、`ChannelProtocolImplemented`（Keithley 为 `true`，PSS 当前为 `false`）。
- **`DigitalMultimeterCapabilities`**：`Model`、`ModelId`、`DisplayName`、`SupportedConnectionModes`、`MaximumCurrentRangeAmps`（DMM7512 为 `3` A；DMM6500 为 `null`）、`SupportsTriggeredDigitizer`、`IsDualModuleChassis`（DMM7512 为 `true`）。

#### 3. 源表配置与读数模型（`Instrument.Models`）

**`SmuSourceSettings(SourceMode Mode, double ComplianceLimit)`（源输出设置）**

| 成员 | 类型 | 单位 | 默认值 / 规则 | 说明 |
| --- | --- | --- | --- | --- |
| `Mode` | `SourceMode` | 枚举 | 必填 | `Current`（电流源）或 `Voltage`（电压源） |
| `ComplianceLimit` | `double` | **V**（电流源时）<br>**A**（电压源时） | 必填，有限正数 | 相反电气量的保护钳位上限 |
| `SourceRange` | `double?` | 与 `Mode` 同单位 | `null`（自动量程） | 固定源输出量程；设定值绝对值不得超过它 |
| `SenseMode` | `SmuSenseMode` | 枚举 | `TwoWire` | 两线本地感测或四线远端 Kelvin 感测 |

**`SmuMeasurementSettings`（采样设置）**

| 属性 | 类型 | 单位 | 默认值 / 规则 | 说明 |
| --- | --- | --- | --- | --- |
| `CurrentRangeAmps` | `double?` | A | `null`（自动量程） | 电流测量固定量程（正数） |
| `VoltageRangeVolts` | `double?` | V | `null`（自动量程） | 电压测量固定量程（正数） |
| `Nplc` | `double` | 电源周期 | `0.001` | 积分时间（2600B 常规模式限制在 `0.001 ~ 25`） |
| `Delay` | `TimeSpan` | 时间 | `TimeSpan.Zero` | 采样前等待延时（`>= 0`） |

**`SmuReading` 与 `SmuSweepPoint`**
- `SmuReading(double CurrentAmps, double VoltageVolts)`：有符号电流（A）与电压（V）；硬件返回 `9.9e37` 过量程时驱动直接抛出 `InstrumentCommandException`。
- `SmuSweepPoint(double Setpoint, SmuReading Reading)`：扫描单点设定值与实测 `SmuReading`。

**`SmuTriggerSettings`（数字触发线设置）**

| 属性 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `InputLine` | `int?` | `null` | 可选外部启动输入 DIO 线号（Keithley 2600B 支持 `1 ~ 14`，上升沿触发） |
| `OutputLines` | `IReadOnlyList<int>` | `[]` | 逐点输出低有效触发脉冲的 DIO 线号列表（`1 ~ 14`，不可重复或与输入线冲突） |
| `OutputPulseWidth` | `TimeSpan` | `10 µs` | 数字触发脉冲宽度（必须为正数，独立于模拟输出脉宽） |

**`SmuPulseSettings`（常规 TSP 重复脉冲）**

| 属性 | 类型 | 含义与约束 |
| --- | --- | --- |
| `Source` | `SmuSourceSettings` | 源模式、保护限值与量程 |
| `Level` | `double` | 脉冲设定电平（A 或 V） |
| `PulseWidth` | `TimeSpan` | 模拟脉冲宽度（`> Measurement.Delay` 且 `<= Period`） |
| `Period` | `TimeSpan` | 相邻脉冲起点间隔（`> Measurement.Delay`） |
| `Measurement` / `Trigger` | `SmuMeasurementSettings` / `SmuTriggerSettings` | 脉冲内采样与数字触发配置 |

**`SmuSweepSettings`（常规阶梯/脉冲扫描）**

| 属性 | 类型 | 含义与约束 |
| --- | --- | --- |
| `Source` | `SmuSourceSettings` | 源模式、保护限值与量程 |
| `Start` / `End` | `double` | 起止设定电平（A 或 V） |
| `PointCount` | `int` | 总点数（含首尾端点，`2 ~ 1,000,000`） |
| `PointInterval` | `TimeSpan` | 逐点定时器间隔（设 `PulseWidth` 时即脉冲周期） |
| `PulseWidth` | `TimeSpan?` | 常规模拟脉宽；`null` 表示直流阶梯扫描 |
| `Measurement` / `Trigger` | `SmuMeasurementSettings` / `SmuTriggerSettings` | 每点采样与触发配置 |

**`SmuFastPulseSettings`（2601B-PULSE 专用快沿电流脉冲）**

| 属性 | 类型 | 单位 / 硬件约束 |
| --- | --- | --- |
| `StartAmps` / `EndAmps` | `double` | 起止脉冲电流（A）；单点时两者必须相同；绝对值不能超过 `CurrentRangeAmps` |
| `PointCount` | `int` | 脉冲数（`1 ~ 1,000,000`） |
| `PulseWidth` | `TimeSpan` | 硬件脉宽（最小 `10 µs`，最大 `65 ms`） |
| `Period` | `TimeSpan` | 脉冲周期（必须 `> PulseWidth`） |
| `CurrentRangeAmps` | `double` | 仅限 **`1`、`5` 或 `10` A** |
| `VoltageRangeVolts` | `double` | 仅限 **`5` 或 `10` V** |
| `SenseVoltageLimitVolts` | `double` | Sense 端保护电压（`VoltageRangeVolts` 的 **5% ~ 200%**） |
| `ForceVoltageLimitVolts` | `double` | Force 端保护电压（**2 ~ 40 V**） |
| `MeasurementDelay` | `TimeSpan` | 脉冲起点至采样窗口开始的延时（`> 0` 且 `<= PulseWidth - MeasurementAperture`） |
| `MeasurementAperture` | `TimeSpan` | 采样积分窗口（最小 `1 µs`，不使用 NPLC） |
| `Trigger` | `SmuTriggerSettings` | 启用触发输出时须 `OutputPulseWidth < Period` |

#### 4. 万用表模型与 `UnitCatalog`

- `Measurement(double Value, MeasurementFunction Function, string Channel, string RawResponse)`：常规直流点测结果（DMM6500 为 `dmm6500`，DMM7512 双模块为 `module1` / `module2`）。
- `InstrumentError(int Code, string Message, string RawResponse)`：`SYST:ERR?` 错误返回（`Code == 0` 无错）。
- `DmmTriggerSettings(MeasurementFunction Function, double Range, int SampleRate = 1_000_000)`：
  - `Function` 仅限 `Voltage` / `Current`；`Range` 为正数固定量程（DMM7512 电流 `<= 3 A`）；
  - `SampleRate` 范围 `1,000 ~ 1,000,000` S/s；`SamplesPerTrigger` 默认 `1`（总点数 `triggerCount * SamplesPerTrigger <= 1,000,000`）；
  - `Delay` 为 `0 ~ 10,000` s；`DigitalInputLine` 为 `null`（背板 `EXT TRIG`）或 `1 ~ 6`（数字 I/O）。
- `DmmTriggeredSample(double Value, double RelativeSeconds)`：数字化读数与相对缓冲区首样本秒数。
- **`Instrument.Units.UnitCatalog`**：内置 `Ampere`(`A`)、`Milliampere`(`mA`)、`Microampere`(`uA`/`μA`)、`Volt`(`V`)、`Millivolt`(`mV`)、`Watt`(`W`)、`Milliwatt`(`mW`)、`Microwatt`(`uW`/`μW`) 线性换算（`ParseValue` / `Convert` / `Format`）。

---

### 5.4 统一工厂、核心接口与安全扩展方法

#### 1. `SourceMeterFactory` 与 `DigitalMultimeterFactory`（命名空间 `Instrument`）

| 工厂方法 / 属性 | 形参说明 | 返回值与行为 |
| --- | --- | --- |
| `SourceMeterFactory.SupportedModels` / `GetCapabilities` | `SourceMeterModel` | 获取 6 款源表的 `SourceMeterCapabilities` |
| `SourceMeterFactory.Create` | `(SourceMeterModel \| string modelIdOrName, InstrumentOption)` | 创建未打开连接的 `ISourceMeter`（支持 `"keithley.2602b"`、`"2601B-PULSE"`、`"PSS 13041"` 等） |
| `SourceMeterFactory.CreateTcp` / `CreateSerial` | 快捷参数 | TCP 快捷（Keithley 自动配 5030 DST）/ COM 串口快捷创建 |
| `SourceMeterFactory.ConnectAndDetectAsync` | `(InstrumentOption, CommandOptions?, traceHandler?)` | 打开连接 → `*IDN?` 自动探测（`2601B-PULSE` 优先于 `2601B`）→ 完成 `InitializeAsync` 返回 `ISourceMeter` |
| `DigitalMultimeterFactory.SupportedModels` / `GetCapabilities` | `DigitalMultimeterModel` | 获取 DMM6500 / DMM7512 能力 |
| `DigitalMultimeterFactory.Create` / `CreateTcp` | `(DigitalMultimeterModel \| string, InstrumentOption)` | DMM7512 返回单模块 `KeithleyDmm7512Module` |
| `DigitalMultimeterFactory.CreateDualModuleDmm7512` | `(InstrumentOption module1, InstrumentOption module2)` | 创建双 IP 宿主 `KeithleyDmm7512`（构造或打开第二模块失败自动清理第一模块） |
| `DigitalMultimeterFactory.ConnectAndDetectAsync` | `(InstrumentOption, CommandOptions?, traceHandler?)` | `*IDN?` 自动识别并完成初始化 |

#### 2. `ISourceMeter` 与六大通道能力接口（`Instrument.Interfaces`）
- `ISourceMeter`：公开 `Capabilities`、`ConnectionMode`、`Identity`、`IsConnected`、`ConnectionState`、`ConnectionStateChanged`、`SupportsDeviceClear`、`TraceHandler`、`ChannelCount`、`Channels`；通过 `Channel(int physicalNumber)`（从 1 起）或 `Channel(string name)` 索引通道；提供 `Open/OpenAsync`、`Close/CloseAsync`、`Reconnect/ReconnectAsync`、`Dispose/DisposeAsync`、`InitializeAsync`、`ResetAsync`、`ClearStatusAsync`、`ClearDeviceAsync`、`DisableAllOutputs()`，以及原始 `IInstrument` 成员 `Execute`/`Query`/`Read`（有通道运行中发送无关裸命令会被 `ValidateTransaction` 拦截）。

| 通道能力接口 | 继承关系 | 核心成员与语义 |
| --- | --- | --- |
| `ISmuChannel` | — | `PhysicalNumber`（`int`，从 1 起）、`Name`（`string`） |
| `ISmuOutputChannel` | `: ISmuChannel` | `bool IsOutputOffConfirmed`；`void DisableOutput()`（独立通信预算关断并回读确认） |
| `IDcSourceChannel` | `: ISmuOutputChannel` | `void EnableOutput(double level, SmuSourceSettings settings, CancellationToken = default)`（可多直流通道并行输出） |
| `ISmuPointMeasurementChannel` | `: ISmuChannel` | `SmuReading Measure(SmuMeasurementSettings? = null, CommandOptions? = null)`（保持当前输出状态采集 I/V） |
| `IPulsedSourceChannel` | `: ISmuOutputChannel` | `EnablePulseOutput(SmuPulseSettings, CancellationToken)`（独占触发）；`ReadPulseSample(CommandOptions?)` |
| `ISmuSweepChannel` | `: ISmuChannel` | `IReadOnlyList<SmuSweepPoint> RunSweep(SmuSweepSettings, CommandOptions?)`（独占触发，完成后自动关断确认） |
| `ISmuFastPulseChannel` | `: ISmuChannel` | `IReadOnlyList<SmuSweepPoint> RunFastPulseSweep(SmuFastPulseSettings, CommandOptions?)`（仅 2601B-PULSE，退出恢复常规模式并关断） |

#### 3. `IDigitalMultimeter`、`ITriggeredDigitizer` 与 `KeithleyDmm7512`
- `IDigitalMultimeter`：除连接生命周期、`ClearDeviceAsync` 与错误队列 `GetNextError` 外，提供 `MeasureDcVoltage`、`MeasureDcCurrent`、`MeasureResistance`、`MeasureFourWireResistance`（可选 `double? range = null` 自动量程与 `double? nplc = null`、`CommandOptions? options = null`）。
- `ITriggeredDigitizer`：`CaptureTriggered<TResult>(DmmTriggerSettings settings, int triggerCount, Func<CommandOptions, TResult> runTriggerSource, CommandOptions? options = null)`：配置 `defbuffer2` → 武装并轮询进入 `WAITING` → 用剩余时间预算回调 `runTriggerSource` → 等回 `IDLE` 校验溢出与样本数并读回 `DmmTriggeredSample`；异常时以独立预算发送 `:ABOR`。
- `KeithleyDmm7512`：暴露 `Module1`、`Module2`（均为 `ITriggeredDigitizer`）、`IsConnected`、`TraceHandler` 与双模块统一生命周期方法。

#### 4. `SourceMeterExtensions` 与 `DigitalMultimeterExtensions`

| 类 / 方法 | 用途与安全保障 |
| --- | --- |
| `GetChannel<TCapability>(1 / "a")` / `TryGetChannel<TCapability>(...)` | 强类型获取通道能力接口，不支持时 `GetChannel` 抛 `NotSupportedException` |
| `DisableAllOutputsAsync(CancellationToken)` | 异步关断所有在用通道 |
| **`MeasureDc` / `MeasureDcAsync`** | 自动执行 `EnableOutput → Measure → finally DisableOutput`，关断失败异常附加到 `Data["OutputShutdownError"]` |
| **`MeasureVoltageAtCurrent` / `MeasureVoltageAtCurrentAsync`** | 恒流测压（Vf）并自动关断，推荐 `SmuSenseMode.FourWire` |
| **`MeasureCurrentAtVoltage` / `MeasureCurrentAtVoltageAsync`** | 恒压测流（反偏暗电流传负电压）并自动关断 |
| **`WithDcOutput` / `WithDcOutputAsync`** | 保持偏置期间执行外部动作（如 OSA 扫描），正常/异常退出均自动确认关断 |
| **`RunCurrentSweep(Async)` / `RunVoltageSweep(Async)`** | 阶梯 / 脉冲扫描快捷入口 |
| 异步通道/DMM 包装 | `EnableOutputAsync`、`DisableOutputAsync`、`MeasureAsync`、`EnablePulseOutputAsync`、`ReadPulseSampleAsync`、`RunSweepAsync`、`RunFastPulseSweepAsync`、`MeasureDcVoltageAsync`、`MeasureDcCurrentAsync`、`MeasureResistanceAsync`、`MeasureFourWireResistanceAsync`、`GetNextErrorAsync`、`ClearErrorsAsync`、`CaptureTriggeredAsync` |

---

### 5.5 安全关断与通道状态机机制

1. **先登记关断、再发送加电**：`SmuChannel.RunOutput` 在写加电脚本前先登记 `_shutdown` 回调，即使在发送途中被取消也会执行 `ShutDown()`。
2. **回读确认方为关断**：`ShutDown()` 发完关断后查询 `print(smua.source.output)`，确认返回 `0` 才将 `IsOutputOffConfirmed = true`；失败直接调用 `FaultRun()` 标记连接为 `Faulted`，禁止继续复用。
3. **多通道与触发并发规则**：
   - 2602B 的通道 A/B 可同时作为常规直流通道输出；
   - `EnablePulseOutput`、`RunSweep`、`RunFastPulseSweep` 独占整机硬件触发器，期间拒绝其它通道触发操作与无关裸指令；
   - 有通道在运行输出/扫描时，主动调用 `Close()`、`ResetAsync()`、`ReconnectAsync()` 会被拒绝；`Dispose()` 会先自动关断全部输出通道再关闭物理连接。

---

### 5.6 实际接入案例大全（9 大完整可运行案例）

#### 案例 1：独立程序 — TCP 直连 Keithley 2602B 恒流测压（自动关断）

```csharp
using Instrument;
using Instrument.Interfaces;
using Instrument.Models;

await using var smu = SourceMeterFactory.CreateTcp(
    SourceMeterModel.Keithley2602B,
    ipAddress: "192.168.1.10",
    port: 5025,
    timeoutMs: 3000);

smu.TraceHandler = e => Console.WriteLine($"[{e.Direction}] {e.Content} ({e.Duration.TotalMilliseconds:F1}ms)");

await smu.OpenAsync();
await smu.InitializeAsync();
Console.WriteLine($"设备: {smu.Identity}, 当前接口: {smu.ConnectionMode}");

// 取物理通道 1 (smua)，以 50 mA 恒流、四线法、限压 5 V 测正向压降 Vf，结束后自动关断
var ch1 = smu.Channel(1);
var reading = await ch1.MeasureVoltageAtCurrentAsync(
    currentAmps: 0.050,
    voltageLimitVolts: 5.0,
    senseMode: SmuSenseMode.FourWire,
    measurement: new SmuMeasurementSettings { Nplc = 1.0, Delay = TimeSpan.FromMilliseconds(5) });

Console.WriteLine($"实测电流: {reading.CurrentAmps * 1000:F3} mA, 实测电压 Vf: {reading.VoltageVolts:F4} V");
```

#### 案例 2：独立程序 — 恒压测量暗电流（反向偏压）

```csharp
using Instrument.Interfaces;
using Instrument.Models;

var chB = smu.GetChannel<ISmuChannel>("b");
// 施加 -5 V 反偏、限流 10 mA，使用 100 µA 固定电流量程测暗电流
var dark = await chB.MeasureCurrentAtVoltageAsync(
    voltageVolts: -5.0,
    currentLimitAmps: 0.010,
    measurement: new SmuMeasurementSettings { CurrentRangeAmps = 1e-4, Nplc = 1.0 });

Console.WriteLine($"暗电流: {dark.CurrentAmps * 1e9:F2} nA");
```

#### 案例 3：保持直流偏置期间协同外部设备操作（`WithDcOutputAsync`）

```csharp
using Instrument.Interfaces;
using Instrument.Models;

var dcChannel = smu.GetChannel<IDcSourceChannel>(1);
var sourceConfig = new SmuSourceSettings(SourceMode.Current, ComplianceLimit: 5.0)
{
    SenseMode = SmuSenseMode.FourWire
};

// 加电 100 mA -> 等待外部光谱仪扫描完成 -> 无论成功或异常自动确认关断源表
var spectrum = await dcChannel.WithDcOutputAsync(
    level: 0.100,
    source: sourceConfig,
    operation: async ct => await osa.SweepAsync(sweepSettings, new CommandOptions { CancellationToken = ct }));
```

#### 案例 4：阶梯与常规脉冲扫描（LIV 源表侧）

```csharp
using Instrument.Interfaces;
using Instrument.Models;

var sweepChannel = smu.GetChannel<ISmuSweepChannel>(1);

// 0 mA -> 200 mA，共 101 点，每点间隔 10 ms，脉宽 1 ms（直流阶梯扫描将 pulseWidth 留空即可）
var points = await sweepChannel.RunCurrentSweepAsync(
    startAmps: 0.0,
    endAmps: 0.200,
    pointCount: 101,
    pointInterval: TimeSpan.FromMilliseconds(10),
    voltageLimitVolts: 5.0,
    pulseWidth: TimeSpan.FromMilliseconds(1),
    senseMode: SmuSenseMode.FourWire);

foreach (var pt in points)
    Console.WriteLine($"I_set={pt.Setpoint * 1000:F1} mA, I_meas={pt.Reading.CurrentAmps * 1000:F2} mA, V_meas={pt.Reading.VoltageVolts:F4} V");
```

#### 案例 5：Keithley 2601B-PULSE 专用快沿电流脉冲扫描（GPIB / USB-TMC）

```csharp
using BarChip.Hardware.Visa;
using Instrument;
using Instrument.Interfaces;
using Instrument.Models;

// 也可使用 VisaOption.FromUsb("0x05E6", "0x2601", "1234567") 或 VisaResourceDiscovery.FindUsbTmcResources()
await using var pulser = SourceMeterFactory.Create(
    SourceMeterModel.Keithley2601BPulse,
    VisaOption.FromGpib(address: 26));

await pulser.OpenAsync();
var fastChannel = pulser.GetChannel<ISmuFastPulseChannel>(1);

var pulsePoints = await fastChannel.RunFastPulseSweepAsync(new SmuFastPulseSettings(
    StartAmps: 0.2,
    EndAmps: 2.0,
    PointCount: 19,
    PulseWidth: TimeSpan.FromMicroseconds(50),          // 50 µs 硬件脉宽
    Period: TimeSpan.FromMilliseconds(5),               // 5 ms 周期（占空比 1%）
    CurrentRangeAmps: 5,                                // 仅限 1 / 5 / 10 A
    VoltageRangeVolts: 10,                              // 仅限 5 / 10 V
    SenseVoltageLimitVolts: 8,                          // 电压量程的 5% ~ 200%
    ForceVoltageLimitVolts: 15,                         // 2 ~ 40 V
    MeasurementDelay: TimeSpan.FromMicroseconds(30),    // 30 µs 处开始采
    MeasurementAperture: TimeSpan.FromMicroseconds(15)  // 脉内积分 15 µs
));
```

#### 案例 6：DMM6500 与 DMM7512 双模块独立调用

```csharp
using BarChip.Hardware.Core.Interfaces;
using Instrument;
using Instrument.Interfaces;

// 1) 单台 DMM6500
await using var dmm = DigitalMultimeterFactory.CreateTcp(DigitalMultimeterModel.KeithleyDmm6500, "192.168.1.20", 5025);
await dmm.OpenAsync();
var volt = await dmm.MeasureDcVoltageAsync(range: null, nplc: 1);
Console.WriteLine($"DCV: {volt.Value} V ({volt.Function})");

// 2) DMM7512 双模块机箱
await using var dmm7512 = DigitalMultimeterFactory.CreateDualModuleDmm7512(
    new LanOption { IpAddress = "192.168.1.31", Port = 5025 },
    new LanOption { IpAddress = "192.168.1.32", Port = 5025 });
dmm7512.TraceHandler = e => Console.WriteLine($"{e.Direction}: {e.Content}");
await dmm7512.OpenAsync();
await dmm7512.InitializeAsync();
var m1 = await dmm7512.Module1.MeasureDcVoltageAsync();
var m2 = await dmm7512.Module2.MeasureDcCurrentAsync(range: 1.0); // DMM7512 最大 3 A
```

#### 案例 7：独立程序 — 源表 + 万用表硬件边沿同步扫描

```csharp
using BarChip.Hardware.Core.Interfaces;
using Instrument.Interfaces;
using Instrument.Models;

var sweepChannel = smu.GetChannel<ISmuSweepChannel>(1);
var digitizer = (ITriggeredDigitizer)dmm;

var sweepSettings = new SmuSweepSettings(
    new SmuSourceSettings(SourceMode.Current, ComplianceLimit: 5.0),
    Start: 0.01, End: 0.10, PointCount: 10, PointInterval: TimeSpan.FromMilliseconds(2))
{
    Trigger = new SmuTriggerSettings
    {
        OutputLines = [1], // DIO1 接 DMM EXT TRIG IN
        OutputPulseWidth = TimeSpan.FromMicroseconds(10)
    }
};

var dmmSettings = new DmmTriggerSettings(
    Function: MeasurementFunction.Current,
    Range: 0.01,
    SampleRate: 1_000_000)
{
    SamplesPerTrigger = 1,
    Delay = TimeSpan.FromMicroseconds(50)
};

var (smuPoints, dmmSamples) = await digitizer.CaptureTriggeredAsync(
    dmmSettings,
    triggerCount: sweepSettings.PointCount,
    runTriggerSource: budget => sweepChannel.RunSweep(sweepSettings, budget),
    options: new CommandOptions { Timeout = TimeSpan.FromSeconds(15) });
```

#### 案例 8：未知型号自动探测（`*IDN?`）与 `Faulted` 状态检查

```csharp
using BarChip.Hardware.Core.Interfaces;
using Instrument;
using Instrument.Interfaces;

var option = new LanOption { IpAddress = "192.168.1.10", Port = 5025, Timeout = 3000 };
await using var smu = await SourceMeterFactory.ConnectAndDetectAsync(option);

Console.WriteLine($"识别型号: {smu.Capabilities.DisplayName}, 通道数: {smu.ChannelCount}");
if (smu.ConnectionState == CommunicationState.Faulted)
{
    await smu.ReconnectAsync();
}
```

> 注意：由运行时或工厂管理的 `Faulted` 会话，若主动关断输出确认失败，生产中推荐由连接所有者销毁旧实例并新建会话，而不是直接复用状态未知连接。

#### 案例 9：在 `BarChip` 系统中（Action 与脚本）通过工位租约调用

```csharp
using BarChip.Flow.Extensions;
using BarChip.Hardware.Abstractions;
using FlowEngine;
using Instrument.Interfaces;
using Instrument.Models;

using var lease = await hardware.AcquireSourceChannelAsync(context, StationSourceRole.LdOutput, cancellationToken);
ISmuChannel channel = lease.Device;

var vfReading = await channel.MeasureVoltageAtCurrentAsync(
    currentAmps: 0.05,
    voltageLimitVolts: 5.0,
    senseMode: SmuSenseMode.FourWire,
    cancellationToken: cancellationToken);
```

---

### 5.7 扩展新源表 / 万用表型号开发指南

以下展示 Keithley 2602B 的实际 `[HardwareModel]` 与多通道注册结构；`HardwareDriverRegistry.CreateBuiltIn()` 与 `HardwareModelCatalog.Discover(...)` 会自动发现程序集内标注 `[HardwareModel]` 且具有公开 `(InstrumentOption options)` 构造函数的驱动类，无需单独注册 Prism 服务。

```csharp
using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;

namespace Instrument.Implements;

[HardwareModel("keithley.2602b", "Keithley 2602B", PhysicalChannelCount = 2,
    SupportedConnectionModes =
    [
        InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial,
        InstrumentConnectionMode.Gpib, InstrumentConnectionMode.Vxi11, InstrumentConnectionMode.UsbTmc
    ])]
public sealed class Keithley2602B : Keithley2600BSourceMeterBase
{
    public Keithley2602B(InstrumentOption options) : base(options)
    {
        ChannelA = new TspSmuChannel(this, 1, "a", "smua");
        ChannelB = new TspSmuChannel(this, 2, "b", "smub");
        RegisterChannel(ChannelA);
        RegisterChannel(ChannelB);
    }

    public TspSmuChannel ChannelA { get; }
    public TspSmuChannel ChannelB { get; }
}
```

1. **新增源表型号**：继承 `SourceMeter`（Keithley 2600B 继承 `Keithley2600BSourceMeterBase`），标注 `[HardwareModel(...)]`，重写 `Capabilities` 与 `ValidateIdentity(string)`，注册物理通道并在 `SourceMeterModel` / `SourceMeterFactory` 登记；若需扩展硬件页预置可选档位，同步维护 `Instrument/Models/SourceRanges.cs`（仅在实机验证后标记 `Verified=true`）。
2. **新增数字万用表型号**：继承 `ScpiDigitalMultimeter` 或 `ScpiTriggeredDigitalMultimeter`，标注 `[HardwareModel(...)]`，重写 `Capabilities` 与 `ValidateIdentity`（按需重写 `MaximumCurrentRangeAmps` 与 `ConfigureExternalTriggerInput()`），在 `DigitalMultimeterModel` / `DigitalMultimeterFactory` 登记。

---

### 5.8 源表与万用表常见问题排查（FAQ）

1. **为什么普赛斯 `PSS 13041/13042/13043` 调用 `GetChannel<IDcSourceChannel>(1)` 会报错？**  
   当前 `PssSmuChannel` 仅公开通道身份与连接（`Capabilities.ChannelProtocolImplemented == false`），尚待厂方补充完整编程手册后接入通道能力接口；调试阶段可通过 `Execute` / `Query` 收发原始协议指令。
2. **为什么建议优先用 `MeasureDc` / `WithDcOutput` 而非手写 `EnableOutput` + `Measure` + `DisableOutput`？**  
   手写逻辑在异常、超时或用户点击取消时极易遗漏 `DisableOutput()` 导致芯片长期过流烧毁；扩展方法内置 `try / finally` 确认关断并保留 `Data["OutputShutdownError"]` 清理异常。
3. **2601B-PULSE 的 `RunFastPulseSweep` 中途被取消或抛异常，会一直卡在 Pulser 模式吗？**  
   不会。`TspFastPulseChannel` 的关断回调注册了 `restoreConventionalMode: true`，关断流程会下发 `smua.pulser.enable = smua.DISABLE` 自动切回常规 TSP 模式。
4. **通道还在输出或扫描时为什么不能调 `Close()` 或 `ReconnectAsync()`？**  
   强行断连会让仪器保持危险输出状态且失去确认机会。请先执行 `DisableOutput()` 或 `DisableAllOutputs()`，再断开或重连。
5. **DMM7512 连接时一直报超时或无响应怎么办？**  
   DMM7512 出厂默认指令集为 **TSP**，而本驱动使用 **SCPI**。请先打开仪器两个独立 IP 模块的 Web 虚拟面板，分别将命令集切换为 SCPI 后再连接。

---

## 第六章 Spectrometer 光谱仪完整编程手册

本章面向**外部独立集成程序**与 **`BarChip` 测试系统开发者**，完整提供 `Spectrometer` 类库与传输层的架构分层、4 大系列型号差异、连接配置与 `CommunicationState` 状态机、全部枚举与数据模型、21 项分析结果覆盖矩阵、`SpectrometerFactory`、`ISpectrometer` 全部方法、`SpectrometerExtensions` 四大类扩展、异常体系、**8 大完整代码案例**、新型号扩展方法以及 6 项常见排查 FAQ。

### 6.1 类库架构、依赖选型与 4 大型号协议差异

#### 1. 架构与依赖边界

```mermaid
flowchart TD
    App["外部应用程序 / BarChip Action 与脚本"]
    Factory["SpectrometerFactory（创建与 *IDN? 自动探测）"]
    Ext["SpectrometerExtensions（增量改参 / 快捷扫描扩展）"]
    Iface["ISpectrometer / SpectrometerBase（会话事务 / 超时 / 重连 / 轮询）"]
    Drivers["型号协议驱动：Aq6370 / Cy6362D / Ae8600 / Ms9740"]
    Core["BarChip.Hardware.Core（InstrumentBase / ICommunication / LanOption / CustomCommunicationOption）"]
    Visa["BarChip.Hardware.Visa（VisaOption / VisaCommunication / NI-VISA）"]
    Host["BarChip.Hardware（BorrowedInstrumentOption 借用连接）"]

    App --> Factory
    App --> Ext
    App --> Iface
    Ext --> Iface
    Factory --> Drivers
    Iface --> Drivers
    Drivers --> Core
    Core --> Visa
    Host --> Core
```

| 接入场景 | 必选程序集 / 项目引用 | 外部运行环境要求 | 适用说明 |
| --- | --- | --- | --- |
| **仅使用 TCP Socket（LAN）** | `Spectrometer.dll`<br>`BarChip.Hardware.Core.dll` | .NET 6 及以上，**无需安装 NI-VISA** | 适用于 AQ6370、CY6362D、AE8600 网口控制 |
| **使用 GPIB / VXI-11（含 MS9740）** | `Spectrometer.dll`<br>`BarChip.Hardware.Core.dll`<br>`BarChip.Hardware.Visa.dll`<br>`NationalInstruments.Common.dll`<br>`NationalInstruments.VisaNS.dll` | .NET 6 及以上 + 本机安装 **NI-VISA 运行时** | 适用于 MS9740 及全部型号的 GPIB / VXI-11 接口 |
| **第三方 VISA / 自研传输 / 单元测试** | `Spectrometer.dll`<br>`BarChip.Hardware.Core.dll` | .NET 6 及以上 | 实现 `ICommunication` 并通过 `CustomCommunicationOption` 注入 |

> 建议一并随库部署对应的 `.xml` 文档注释文件，可在 VS / Rider 中获得完整中文智能提示。

#### 2. 内置 4 大系列型号及协议差异

| 型号系列 | 驱动类 | `SpectrometerModel` 枚举 | 稳定 ID (`ModelId`) | 支持连接方式 | 扫描完成查询命令 | DFB 查询命令 |
| --- | --- | --- | --- | --- | --- | --- |
| Yokogawa `AQ6360 / AQ6370 / B / C / D / E` | `Aq6370` | `Aq6370` | `spectrometer.aq6370` | `Tcp`、`Gpib`、`Vxi11` | `:stat:oper:even?` | 原版 `AQ6370`：`:CALCulate:DATA?`（5 项）<br>其余版本：`:CALCulate:DATA:DFBLD?`（12 项含 `Krms`） |
| `CY6362D` | `Cy6362D` | `Cy6362D` | `spectrometer.cy6362d` | `Tcp`、`Gpib`、`Vxi11` | `:STATus:OPERation:CONDition?` | `:CALCulate:DATA?`（12 项，且按 C++ V1.0.4 未启用平滑） |
| 德力 `AE8X / AE8500 / AE8600` | `Ae8600` | `Ae8600` | `spectrometer.ae8600` | `Tcp`、`Gpib` | `:stat:oper:even?` | `:CALCulate:DATA:DFBLD?`（12 项）；A 轨迹功率查询 `:TRACE:DATA:Y? 0` |
| Anritsu `MS9740 / A / B` | `Ms9740` | `Ms9740` | `spectrometer.ms9740` | `Gpib`、`Vxi11` | `MOD?`（`0` 停止） | `APR? DFBNDW`（11 项）；使用 `CNT`/`SPN`/`WSS`/`SSI`/`DCA?`/`DQA?` |

---

### 6.2 连接配置、动态接口切换与会话状态机

#### 1. `CommunicationState` 状态机

```mermaid
stateDiagram-v2
    [*] --> Closed
    Closed --> Open: Open() / OpenAsync()
    Open --> Closed: Close() / CloseAsync()
    Open --> Faulted: 写出后取消 / 超时 / IO异常 / 协议错误
    Closed --> Faulted: Open 失败
    Faulted --> Open: Reconnect() / ReconnectAsync()（新建底层通道）
    Closed --> Disposed: Dispose() / DisposeAsync()
    Open --> Disposed: Dispose() / DisposeAsync()
    Faulted --> Disposed: Dispose() / DisposeAsync()
```

- `Closed` / `Open` / `Faulted`（一旦在写出查询后超时、取消、断线或响应长度越界即关闭底层连接并标为 `Faulted`，禁止直接 `Open()`，独立程序需 `ReconnectAsync()`）/ `Disposed`。
- `CommunicationStateChanged(CommunicationState State, Exception? Error)`：状态变化事件。

#### 2. 连接配置与动态选择连接方式
`InstrumentOption`（基类，`Timeout = 3000` ms，`ConnectTimeout = null`）衍生出以下具体配置：
- `new LanOption { IpAddress = "192.168.1.100", Port = 10001, Timeout = 3000, ConnectTimeout = 5000 }` → `Tcp`
- `VisaOption.FromGpib(address: 1, board: 0, timeoutMs: 3000)` → `Gpib`（`GPIB0::1::INSTR`）
- `VisaOption.FromVxi11("192.168.1.101", instrumentName: "inst0", board: 0, timeoutMs: 3000)` → `Vxi11`（`TCPIP0::...::inst0::INSTR`）
- `VisaOption.FromResource(resourceName, timeoutMs)` → 按资源名自动识别模式
- `new CustomCommunicationOption(mode, () => new MyComm(), timeout: 3000)` → 工厂委托（`CanRecreateCommunication == true`，支持 `Reconnect` / `ConnectAndDetectAsync`）
- `new CustomCommunicationOption(mode, commInstance, timeout: 3000)` → 单实例注入（`CanRecreateCommunication == false`）

```csharp
using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Visa;
using Spectrometer;
using Spectrometer.Enums;
using Spectrometer.Interfaces;

// 1. 建连前查询某型号支持接口（例如用于 UI 下拉禁选）
var supportedModes = SpectrometerFactory.GetCapabilities(SpectrometerModel.Ms9740).SupportedConnectionModes;
bool supportsTcp = supportedModes.Contains(InstrumentConnectionMode.Tcp); // false（MS9740 用 VXI-11）

// 2. 运行时动态切换连接方式
InstrumentConnectionMode selectedMode = InstrumentConnectionMode.Vxi11;
InstrumentOption activeOption = selectedMode switch
{
    InstrumentConnectionMode.Tcp => new LanOption { IpAddress = "192.168.1.100", Port = 10001, Timeout = 3000, ConnectTimeout = 5000 },
    InstrumentConnectionMode.Gpib => VisaOption.FromGpib(address: 1, board: 0, timeoutMs: 3000),
    InstrumentConnectionMode.Vxi11 => VisaOption.FromVxi11("192.168.1.101", instrumentName: "inst0", timeoutMs: 3000),
    _ => throw new NotSupportedException($"未配置的连接方式: {selectedMode}")
};

await using ISpectrometer osa = SpectrometerFactory.Create(SpectrometerModel.Aq6370, activeOption);
await osa.OpenAsync();       // 仅打开连接，不发指令
await osa.InitializeAsync(); // 显式握手 + *IDN? + 初始化输出格式（若省略则首次 SweepAsync 时自动执行）
Console.WriteLine($"当前连接方式: {osa.ConnectionMode}, 设备身份: {osa.Identity}");
```

#### 3. `CommandOptions` 与 `InstrumentTraceEvent`
- `CommandOptions`（支持嵌套继承外层剩余时间）：`TimeSpan? Timeout`（常规默认 `Communication.DefaultTimeout`，`SweepAsync` / `WaitForSweepCompleteAsync` 默认 **60 秒**）、`CancellationToken`、`MaxResponseBytes`（默认 16 MiB）。
- `InstrumentTraceEvent(DateTimeOffset Timestamp, InstrumentTraceDirection Direction, string Content, TimeSpan Duration, Exception? Error = null)`：`Direction` 取值 `Send` / `Receive` / `Error`。

---

### 6.3 枚举与数据模型全参考（`Spectrometer.Enums` & `Spectrometer.Models`）

#### 1. 核心枚举

| 枚举名 | 成员与含义 |
| --- | --- |
| `SpectrometerModel` | `Aq6370`、`Cy6362D`、`Ae8600`、`Ms9740` |
| `SpectrumAnalysisMode` | `Dfb`（单模 DFB：SMSR/主次峰/谱宽/偏移）、`FabryPerot`（多纵模 FP：模式数/模式间隔/中心波长/总功率） |
| `SpectrumMedium` | `Air`（空气：`AIR` / `WDP AIR`）、`Vacuum`（真空：`VACUUM` / `WDP VACUUM`） |
| `SpectrumSensitivity` | 横河系 7 档：`NormalHold`(`NHLD`)、`NormalAuto`(`NAUT`)、`Mid`(`MID`)、`High1`(`HIGH1`)、`High2`(`HIGH2`)、`High3`(`HIGH3`)、`Normal`(`NORMAL`) |
| `SpectrumSweepSpeed` | 横河系 2 档：`Normal`（AQ6370/AE8600 `1x`, CY6362D `0`）、`Double`（`2x` / `1`） |

#### 2. `SpectrometerCapabilities` 四型号实际能力矩阵

| 能力项 | `Aq6370` | `Cy6362D` | `Ae8600` | `Ms9740` |
| --- | --- | --- | --- | --- |
| `SupportedResolutions` (nm) | `0.02, 0.05, 0.1, 0.2, 0.5, 1.0, 2.0` | 同左 | 同左 | `0.03, 0.05, 0.07, 0.1, 0.2, 0.5, 1.0` |
| `SupportedSensitivities` | 全部 7 档 | 全部 7 档 | 全部 7 档 | 空列表 |
| `SupportedVideoBandwidthsHz` | 空列表 | 空列表 | 空列表 | `10, 100, 200, 1000, 2000, 10000, 100000, 1000000` |
| `SupportedSampleCounts` | 空（任意正整数 `>= 2`） | 同左 | 同左 | `51, 101, 251, 501, 1001, 2001, 5001, 10001, 20001, 50001` |
| `SupportsAutoSampleCount` (`0`) | `true` | `true` | `true` | `false` |
| `SupportsSweepSpeed` | `true` | `true` | `true` | `false` |
| `SupportsSmoothingSwitch` | `true` | `false` | `true` | `false` |
| `SupportedSmoothingPoints` | 空列表 | 空列表 | 空列表 | `0, 3, 5, 7, 9, 11` |
| `UsesSmsrMask` (`SmsrMaskNm`) | `true` | `true` | `true` | `false` |
| `UsesSmsrSearchResolutionDb` | `false` | `false` | `false` | `true` |

#### 3. `SpectrumSweepSettings` 与 `SpectrumAnalysisSettings` 全字段字典

所有配置字段均为可空类型：**值为 `null` 时不下发命令，沿用仪器当前设置**；`SpectrumSweepSettings.KeepCurrent` 表示所有字段（含 `Analysis`）全为 `null`。

| 成员名 | 类型 | 单位 | 默认值 | 校验规则与互斥 / 型号差异说明 |
| --- | --- | --- | --- | --- |
| `CenterWavelengthNm` | `double?` | nm | `null` | 正数；与起止波长互斥；若同时设 `SpanNm` 须 `SpanNm / 2 < CenterWavelengthNm` |
| `SpanNm` | `double?` | nm | `null` | 正数；与起止波长互斥 |
| `StartWavelengthNm` / `StopWavelengthNm` | `double?` | nm | `null` | 正数，**必须成对**且 `Stop > Start`；横河先查 `STOP?` 防倒挂，MS9740 发 `WSS start,stop` |
| `ResolutionNm` | `double?` | nm | `null` | 有限正数，需在型号支持档位内 |
| `SampleCount` | `int?` | 点 | `null` | 不可 `< 0` 或 `== 1`；`0`（自动）仅限横河系 |
| `AverageCount` | `int?` | 次 | `null` | `> 0`；CY6362D 用 `:TRACe:ATTRibute:RAVG:TRA`；MS9740 传 `1` 关闭平均 (`AVT OFF`) |
| `ReferenceLevelDbm` | `double?` | dBm | `null` | 有限数值（允许负数与 0） |
| `LevelScaleDbPerDivision` | `double?` | dB/div | `null` | 正数（MS9740 初始化默认为 `10`） |
| `Sensitivity` | `SpectrumSensitivity?` | 枚举 | `null` | **仅横河系**（MS9740 抛 `NotSupportedException`） |
| `VideoBandwidthHz` | `int?` | Hz | `null` | **仅 MS9740**（横河系抛 `NotSupportedException`） |
| `SmoothingEnabled` | `bool?` | — | `null` | **仅 AQ6370 / AE8600**（CY6362D/MS9740 抛异常） |
| `SmoothingPoints` | `int?` | 点 | `null` | **仅 MS9740**（`0, 3, 5, 7, 9, 11`，`0` 关闭） |
| `Medium` | `SpectrumMedium?` | 枚举 | `null` | `Air` 或 `Vacuum` |
| `SweepSpeed` | `SpectrumSweepSpeed?` | 枚举 | `null` | **仅横河系** |
| **`Analysis`** | `SpectrumAnalysisSettings?` | — | **`new()` (DFB)** | **注意陷阱**：仅修改部分参数而不想把设备切回 DFB 时，须显式写 `Analysis = null` 或调扩展方法 |

`SpectrumAnalysisSettings` 字段：
- `Mode`（默认 `SpectrumAnalysisMode.Dfb`）、`WidthThresholdDb`（MS9740 范围 `0.1 ~ 50` dB）、`SmsrMaskNm`（仅横河系 `Dfb` 模式）、`SmsrSearchResolutionDb`（仅 MS9740 `Dfb` 模式 `0.1 ~ 10` dB）。
- 快捷构造：`SpectrumAnalysisSettings.Dfb(widthThresholdDb, smsrMaskNm, smsrSearchResolutionDb)`、`SpectrumAnalysisSettings.FabryPerot(widthThresholdDb)`。

#### 4. `SpectrumMeasurement`、`SpectrumTrace` 与 21 项分析结果覆盖矩阵

- `SpectrumMeasurement`：`Trace` (`SpectrumTrace`) 与可空 `Analysis` (`SpectrumAnalysisResult?`)。
- `SpectrumTrace`：`WavelengthsNm`（严格递增 nm，至少 2 点）、`PowersDbm`（dBm，缺测如 `|x| >= 9e36` 或 `-999.99` 原位存 `double.NaN`）、`RawResponses`（原始文本溯源）。
- `SpectrumAnalysisResult` 公共字段：`Mode`、`RawResponse`、`RawValues`；21 个强类型换算属性矩阵：

| 属性名 | 单位 | 含义 | AQ6370 原版 (DFB) | AQ6370B~E / AE8600 / CY6362D (DFB) | 横河系 (FP) | MS9740 (DFB) | MS9740 (FP) |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `PeakWavelengthNm` | nm | 峰值波长 | ✓ | ✓ | ✓ | ✓ | ✓ |
| `PeakPowerDbm` | dBm | 峰值光功率 | ✓ | ✓ | ✓ | ✓ | ✓ |
| `CenterWavelengthNm` | nm | 分析中心波长 | — | ✓ | ✓ | — | ✓ |
| `SpectralWidthNm` | nm | 所选阈值下光谱宽度 | ✓ | ✓ | ✓ | ✓ | ✓ |
| `SmsrDb` | dB | 总边模抑制比 (SMSR) | ✓ | — | — | ✓ | — |
| `LeftSmsrDb` | dB | 短波长侧（左侧）SMSR | — | ✓ | — | — | — |
| `RightSmsrDb` | dB | 长波长侧（右侧）SMSR | — | ✓ | — | — | — |
| `ModeOffsetNm` | nm | 边模波长偏移 | ✓ | — | — | ✓ | — |
| `LeftModeOffsetNm` | nm | 左侧边模波长偏移 | — | ✓ | — | — | — |
| `RightModeOffsetNm` | nm | 右侧边模波长偏移 | — | ✓ | — | — | — |
| `SignalToNoiseRatioDb` | dB | 信噪比 (SNR) | — | ✓ | — | — | — |
| `TotalPowerDbm` | dBm | 总光功率 | — | ✓ | ✓ | — | ✓ |
| `ModeCount` | 个 | FP 识别模式数 | — | — | ✓ | — | ✓ |
| `ModeSpacingNm` | nm | FP 模式间隔 | — | — | — | — | ✓ |
| `SecondPeakWavelengthNm` | nm | 第二峰波长 | — | — | — | ✓ | — |
| `SecondPeakPowerDbm` | dBm | 第二峰光功率 | — | — | — | ✓ | — |
| `StopBandNm` | nm | 禁带宽度 | — | — | — | ✓ | — |
| `CenterOffsetNm` | nm | 中心波长偏移 | — | — | — | ✓ | — |
| `StandardDeviationNm` | nm | 波长标准差 (σ) | — | — | — | ✓ | ✓ |
| `RmsWidthNm` | nm | 均方根谱宽 | — | ✓ | — | ✓ | — |
| `Krms` | — | Krms 谱宽系数 | — | ✓ | — | — | — |

---

### 6.4 工厂、核心接口（`ISpectrometer`）、扩展与异常体系

#### 1. `SpectrometerFactory`（命名空间 `Spectrometer`）
- `SupportedModels`、`GetCapabilities(SpectrometerModel)`
- `Create(SpectrometerModel, InstrumentOption)` / `Create(string modelIdOrName, InstrumentOption)`（支持 `"spectrometer.aq6370"`、`"AQ6370D"`、`"MS9740A"` 等）/ `CreateTcp(SpectrometerModel, ip, port, timeoutMs = 3000)`
- `ConnectAndDetectAsync(InstrumentOption, CommandOptions? = null, Action<InstrumentTraceEvent>? = null)`：自动握手 → `*IDN?` → 识别型号 → 重建正式驱动并打开初始化（要求 `CanRecreateCommunication == true`）。

#### 2. `ISpectrometer`（继承 `IInstrument`、`IAsyncDisposable`）
- **属性与事件**：`Capabilities`、`ConnectionMode`、`Identity`（未初始化或关闭/重连后为 `null`）、`IsConnected`、`ConnectionState`、`ConnectionStateChanged`、`TraceHandler`、`SweepPollInterval`（默认 `100 ms`，有效区间 `(0, 10 s]`）。
- **生命周期**：`Open(Async)`、`Close(Async)`、`Reconnect(Async)`（借用连接不可重连，抛 `NotSupportedException`）、`Dispose(Async)`。
- **10 个核心业务方法**：
  1. `InitializeAsync(CommandOptions?)`：线程安全幂等握手、`*IDN?` 核对与数据格式初始化（同一连接已初始化即直接返回）。
  2. `ResetAsync(CommandOptions?)`：`*RST` 后立即重新初始化协议格式（保证 ASCII/nm/dBm 不被复位破坏）。
  3. `ClearStatusAsync(CommandOptions?)`：发送 `*CLS`。
  4. `ConfigureAsync(SpectrumSweepSettings, CommandOptions?)`：仅下发非 `null` 字段，**不启动扫描**。
  5. `SweepAsync(SpectrumSweepSettings, CommandOptions?)`：同事务原子完成 `按需初始化 → 配置 → 启动扫描 → 轮询完成 → 读 A 轨迹 → 可选分析`（默认总预算 60s）。
  6. `StartSweepAsync(CommandOptions?)`：激活 A 轨迹并触发单次扫描后立即返回，适合并发协调。
  7. `IsSweepCompleteAsync(CommandOptions?)`：单次非阻塞查询状态位。
  8. `WaitForSweepCompleteAsync(CommandOptions?)`：阻塞轮询直到扫描完成（等待期间取消会将连接标为 `Faulted`）。
  9. `ReadSpectrumAsync(CommandOptions?)`：读取当前 A 轨迹，返回 `SpectrumTrace`。
  10. `ReadAnalysisAsync(SpectrumAnalysisSettings, CommandOptions?)`：写入分析配置并触发读取当前既有 A 轨迹的分析指标。
- **底层 `IInstrument`**：`Execute` / `Query` / `Read`（切勿直接更改仪器输出单位格式以免破坏驱动解析）。

#### 3. `SpectrometerExtensions`（命名空间 `Spectrometer.Interfaces`）

> 所有参数调节扩展方法内部均强制设 `Analysis = null`，不会覆盖前一步配置的 FP / DFB 模式。

| 分类 | 方法列表 |
| --- | --- |
| **波长窗口增量调参** | `SetCenterWavelengthAsync(centerNm)`、`SetSpanAsync(spanNm)`、`SetWavelengthWindowAsync(centerNm, spanNm)`、`SetWavelengthRangeAsync(startNm, stopNm)` |
| **采集参数增量调参** | `SetResolutionAsync(nm)`、`SetReferenceLevelAsync(dBm)`、`SetLevelScaleAsync(dbPerDiv)`、`SetSampleCountAsync(count)`、`SetAverageCountAsync(count)`、`SetSensitivityAsync(enum)` *(横河)*、`SetVideoBandwidthAsync(hz)` *(MS9740)*、`SetSweepSpeedAsync(enum)` *(横河)*、`SetMediumAsync(Air/Vacuum)` |
| **单事务逐点快捷扫描** | `SweepCurrentAsync(analysis?)`、`SweepWindowAsync(centerNm, spanNm, analysis?)`、`SweepRangeAsync(startNm, stopNm, analysis?)`、`SweepTraceAsync(settings?)` *(跳过分析读回)* |
| **分析配置与快捷读取** | `ConfigureAnalysisAsync(settings)`、`ReadDfbAnalysisAsync(widthThresholdDb?, smsrMaskNm?, smsrSearchResolutionDb?)`、`ReadFabryPerotAnalysisAsync(widthThresholdDb?)` |

#### 4. 异常体系与 `Faulted` 规则

| 异常类型 | 触发场景 | 是否 `Faulted` | 处理建议 |
| --- | --- | --- | --- |
| `ArgumentNullException` / `ArgumentOutOfRangeException` / `ArgumentException` | 参数为空/越界、互斥参数共存（起止 vs 中心跨度）、不支持的连接方式 | 否 | 参照 `Capabilities` 与参数约束修正 |
| `NotSupportedException` | 给 MS9740 传 `Sensitivity`、横河传 `VideoBandwidthHz`、借用会话调 `ReconnectAsync` | 否 | 按 `Capabilities` 分支，借用会话不重连 |
| `InstrumentNotConnectedException` | 未调用 `Open` 即发命令 | 否 | 先打开连接 |
| `InvalidOperationException` | `Faulted` 状态直接 `Open` 或已 `Dispose` 后调用 | 保持 | 独立程序调 `ReconnectAsync` |
| `InstrumentCommunicationException` | 底层 `IOException`、`*IDN?` 不匹配、长度越限、交换 `TimeoutException` | **是** | 查 `TraceHandler` 日志，调用 `ReconnectAsync` |
| `OperationCanceledException` | 触发取消令牌 | 启动/等待响应期间：**是**；排队阶段：**否** | 判断 `osa.ConnectionState == Faulted` 并按需重连 |

---

### 6.5 实际接入案例大全（8 大完整可运行案例）

#### 案例 1：独立程序 — TCP 直连 AQ6370 初始化与 DFB 测量（含收发日志）

```csharp
using BarChip.Hardware.Core.Interfaces;
using Spectrometer;
using Spectrometer.Enums;
using Spectrometer.Models;

await using var osa = SpectrometerFactory.CreateTcp(
    SpectrometerModel.Aq6370,
    ipAddress: "192.168.1.100",
    port: 10001,
    timeoutMs: 3000);

// 挂接 SCPI 收发日志
osa.TraceHandler = evt =>
{
    var ms = evt.Duration.TotalMilliseconds;
    Console.WriteLine(evt.Error is null
        ? $"[{evt.Timestamp:HH:mm:ss.fff}] {evt.Direction} ({ms:F1}ms): {evt.Content}"
        : $"[{evt.Timestamp:HH:mm:ss.fff}] ERROR ({ms:F1}ms): {evt.Content} -> {evt.Error.Message}");
};

await osa.OpenAsync();
await osa.InitializeAsync(); // 可选，首次 SweepAsync 也会自动完成握手与格式初始化
Console.WriteLine($"已连接: {osa.Identity}，当前接口: {osa.ConnectionMode}");

var result = await osa.SweepAsync(new SpectrumSweepSettings
{
    CenterWavelengthNm = 1550.0,
    SpanNm = 20.0,
    ResolutionNm = 0.05,
    SampleCount = 0, // 自动点数
    Sensitivity = SpectrumSensitivity.Mid,
    SweepSpeed = SpectrumSweepSpeed.Normal,
    Analysis = SpectrumAnalysisSettings.Dfb(widthThresholdDb: 20, smsrMaskNm: 0.5)
}, new CommandOptions { Timeout = TimeSpan.FromSeconds(45) });

Console.WriteLine($"峰值波长: {result.Analysis?.PeakWavelengthNm:F3} nm");
Console.WriteLine($"峰值功率: {result.Analysis?.PeakPowerDbm:F2} dBm");
Console.WriteLine($"左/右 SMSR: {result.Analysis?.LeftSmsrDb:F2} / {result.Analysis?.RightSmsrDb:F2} dB");
```

#### 案例 2：独立程序 — GPIB / VXI-11 连接 MS9740

```csharp
using BarChip.Hardware.Visa;
using Spectrometer;
using Spectrometer.Enums;
using Spectrometer.Models;

// 按实际现场二选一：
// var option = VisaOption.FromGpib(address: 1, board: 0, timeoutMs: 3000);
var option = VisaOption.FromVxi11(ipAddress: "192.168.1.101", instrumentName: "inst0", timeoutMs: 3000);

await using var osa = SpectrometerFactory.Create(SpectrometerModel.Ms9740, option);
await osa.OpenAsync();

var measurement = await osa.SweepAsync(new SpectrumSweepSettings
{
    StartWavelengthNm = 1540.0,
    StopWavelengthNm = 1560.0,
    ResolutionNm = 0.03,
    SampleCount = 1001,
    VideoBandwidthHz = 1000,
    SmoothingPoints = 0,
    AverageCount = 1,
    LevelScaleDbPerDivision = 10,
    Analysis = SpectrumAnalysisSettings.Dfb(widthThresholdDb: 20, smsrSearchResolutionDb: 0.5)
});

Console.WriteLine($"SMSR: {measurement.Analysis?.SmsrDb:F2} dB, 次峰: {measurement.Analysis?.SecondPeakWavelengthNm:F3} nm");
```

#### 案例 3：未知型号自动探测（`ConnectAndDetectAsync`）与能力驱动配置

```csharp
using BarChip.Hardware.Core.Interfaces;
using Spectrometer;
using Spectrometer.Enums;
using Spectrometer.Models;

var option = new LanOption { IpAddress = "192.168.1.100", Port = 10001, Timeout = 3000 };

// 自动完成握手 -> *IDN? 识别 -> 创建匹配驱动 -> 格式初始化
await using var osa = await SpectrometerFactory.ConnectAndDetectAsync(option);
var cap = osa.Capabilities;

Console.WriteLine($"识别设备: {cap.DisplayName} ({cap.ModelId})");
Console.WriteLine($"支持接口: {string.Join(", ", cap.SupportedConnectionModes)}");
Console.WriteLine($"当前接口: {osa.ConnectionMode}");

// 按实际型号能力动态构造分析参数
var analysis = cap.UsesSmsrMask
    ? SpectrumAnalysisSettings.Dfb(widthThresholdDb: 20, smsrMaskNm: 0.5)
    : SpectrumAnalysisSettings.Dfb(widthThresholdDb: 20, smsrSearchResolutionDb: 0.5);

var res = await osa.SweepAsync(new SpectrumSweepSettings
{
    CenterWavelengthNm = 1550,
    SpanNm = 15,
    ResolutionNm = cap.SupportedResolutions.First(),
    Sensitivity = cap.SupportedSensitivities.Count > 0 ? SpectrumSensitivity.Mid : null,
    VideoBandwidthHz = cap.SupportedVideoBandwidthsHz.Count > 0 ? 1000 : null,
    Analysis = analysis
});
```

#### 案例 4：多点/多波长逐点测试最佳实践（只初始化一次 + 增量改窗扫描）

```csharp
using Spectrometer;
using Spectrometer.Enums;
using Spectrometer.Interfaces;
using Spectrometer.Models;

await using var osa = SpectrometerFactory.CreateTcp(SpectrometerModel.Aq6370, "192.168.1.100", 10001);
await osa.OpenAsync();
await osa.InitializeAsync();

// 1. 批次开始前配置一次公共参数与 FP 分析模式
var fpConfig = SpectrumAnalysisSettings.FabryPerot(widthThresholdDb: 20);
await osa.ConfigureAsync(new SpectrumSweepSettings
{
    ResolutionNm = 0.05,
    Sensitivity = SpectrumSensitivity.Mid,
    SampleCount = 1001,
    ReferenceLevelDbm = 0,
    Analysis = fpConfig
});

// 2. 逐点测试：每个点仅改中心波长与 Span 并立即扫描，不会重新初始化或覆盖 FP 模式
double[] testCentersNm = [1547.5, 1550.0, 1552.5, 1555.0];
foreach (var center in testCentersNm)
{
    var point = await osa.SweepWindowAsync(center, spanNm: 10, analysis: fpConfig);
    Console.WriteLine($"[{center} nm] 峰值={point.Analysis?.PeakWavelengthNm:F3} nm, 模式数={point.Analysis?.ModeCount}");
}

// 3. 如需在扫描前单独微调某个参数（内部 Analysis = null，不影响 FP 模式），直接用 Set* 扩展方法
await osa.SetCenterWavelengthAsync(1550.0);
await osa.SetSpanAsync(20.0);
var traceOnly = await osa.SweepTraceAsync(); // 沿用当前配置仅采集 A 轨迹

// 4. 或完全沿用当前仪器设置直接扫描并读取分析
var currentMeasurement = await osa.SweepCurrentAsync(SpectrumAnalysisSettings.Dfb(widthThresholdDb: 20, smsrMaskNm: 0.5));
```

#### 案例 5：分步并发控制扫描（`StartSweepAsync` + 并发外部动作）

```csharp
using Spectrometer.Interfaces;
using Spectrometer.Models;

osa.SweepPollInterval = TimeSpan.FromMilliseconds(50);

// 先写配置（不动分析模式）
await osa.ConfigureAsync(new SpectrumSweepSettings
{
    CenterWavelengthNm = 1310,
    SpanNm = 15,
    Analysis = null
});

// 触发单次扫描后立即返回
await osa.StartSweepAsync();

// 在光谱仪扫描期间并发执行其他异步工作（例如读取温度、记录日志）
var externalTask = Task.Run(async () =>
{
    await Task.Delay(100);
    Console.WriteLine("扫描期间并发监控完成。");
});

// 阻塞等待光谱仪扫描完成，并与并发任务汇合（也可用 while (!await osa.IsSweepCompleteAsync()) 轮询）
await Task.WhenAll(osa.WaitForSweepCompleteAsync(), externalTask);

// 读取本次 A 轨迹与分析
var trace = await osa.ReadSpectrumAsync();
var analysis = await osa.ReadDfbAnalysisAsync(widthThresholdDb: 20, smsrMaskNm: 0.5);
```

#### 案例 6：取消/超时进入 `Faulted` 后的自动重连恢复

```csharp
using BarChip.Hardware.Core.Interfaces;
using Spectrometer;
using Spectrometer.Enums;
using Spectrometer.Interfaces;
using Spectrometer.Models;

await using var osa = SpectrometerFactory.CreateTcp(SpectrometerModel.Cy6362D, "192.168.1.102", 10001);
await osa.OpenAsync();

using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
try
{
    await osa.SweepWindowAsync(1550, 50,
        options: new CommandOptions { CancellationToken = cts.Token });
}
catch (OperationCanceledException)
{
    Console.WriteLine($"扫描被取消，当前状态: {osa.ConnectionState}");
    if (osa.ConnectionState == CommunicationState.Faulted)
    {
        // 重建底层 Socket，并清零 Identity 以便下次操作自动重新握手与初始化
        await osa.ReconnectAsync();
        var recovered = await osa.SweepWindowAsync(1550, 10, SpectrumAnalysisSettings.Dfb());
        Console.WriteLine($"重连恢复成功，点数: {recovered.Trace.WavelengthsNm.Count}");
    }
}
```

#### 案例 7：接入自定义传输层 / Keysight VISA / 单元测试替身

```csharp
using BarChip.Hardware.Core.Interfaces;
using Spectrometer;
using Spectrometer.Enums;

// 传入工厂委托（支持 ReconnectAsync 与 ConnectAndDetectAsync）
var option = new CustomCommunicationOption(
    InstrumentConnectionMode.Gpib,
    () => new MyKeysightVisaCommunication("GPIB0::1::INSTR"),
    timeout: 5000);

await using var osa = SpectrometerFactory.Create(SpectrometerModel.Ms9740, option);
await osa.OpenAsync();
```

#### 案例 8：在 `BarChip` 系统中（Action 与脚本）通过工位租约调用与写入图表

```csharp
using BarChip.Flow.Extensions;
using BarChip.Hardware.Abstractions;
using BarChip.Hardware.Core.Interfaces;
using FlowEngine;
using Spectrometer.Interfaces;
using Spectrometer.Models;

public async Task ExecuteSampleAsync(IStationHardware hardware, IProcessContext context, CancellationToken cancellationToken)
{
    // 按工位绑定 Key 独占申请光谱仪租约（using 结束仅归还租约，不关闭共享物理连接）
    using var lease = await hardware.AcquireSpectrometerAsync(context, "osa1", cancellationToken);
    ISpectrometer osa = lease.Device;

    // 首次调用自动握手与格式初始化；多点循环只切换中心波长和 Span
    var measurement = await osa.SweepWindowAsync(
        centerWavelengthNm: 1550.0,
        spanNm: 10.0,
        analysis: SpectrumAnalysisSettings.Dfb(widthThresholdDb: 20),
        options: new CommandOptions { CancellationToken = cancellationToken, Timeout = TimeSpan.FromSeconds(30) });

    var run = context.GetData<OperationRunData>();
    run.RecordSpectrum(measurement.Trace.WavelengthsNm.ToArray(), measurement.Trace.PowersDbm.ToArray());
    context.Log($"峰值波长: {measurement.Analysis?.PeakWavelengthNm:F3} nm");
}
```

> C# 脚本节点中自带 `Hardware`、`Context`、`CancellationToken`，并默认导入 `Spectrometer.Interfaces`，可直接调用全部扩展方法。

---

### 6.6 扩展新光谱仪型号开发指南

在 `Spectrometer/Implements/` 下新建类继承 `SpectrometerBase`（不同型号间不要复用具体 SCPI 命令，仅共享 `SpectrumProtocol` 的无命令数值解析/校验工具）：

```csharp
[HardwareModel("spectrometer.newmodel", "NewModel OSA",
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Gpib])]
public sealed class NewModelOsa(InstrumentOption options) : SpectrometerBase(options)
{
    public static SpectrometerCapabilities ModelCapabilities { get; } =
        SpectrometerCapabilities.ForDriver<NewModelOsa>(SpectrometerModel.NewModel) with { ... };

    public override SpectrometerCapabilities Capabilities => ModelCapabilities;
    // 实现以下核心保护/抽象方法...
}
```

| `SpectrometerBase` 方法 | 职责 |
| --- | --- |
| `PrepareSessionCore()`（可选虚方法） | `*IDN?` 前握手（如 TCP Socket 登录认证） |
| `ValidateIdentity(string model)` | 核对 `*IDN?` 第 2 逗号字段，不匹配抛 `InvalidDataException` |
| `InitializeProtocolCore()` | 设置数据格式（ASCII）、波长轴、dBm 与 A 轨迹可写 |
| `ValidateModelSettings(SpectrumSweepSettings)` | 校验型号参数与档位 |
| `ValidateAnalysis(SpectrumAnalysisSettings)` | 校验分析模式与 SMSR 参数 |
| `ConfigureCore(SpectrumSweepSettings)` | 仅对非 `null` 字段发指令；`Analysis` 非空时调 `ConfigureAnalysisCore` |
| `ConfigureAnalysisCore(SpectrumAnalysisSettings)` | 写入分析模式与阈值 |
| `StartSweepCore()` | 激活 A 轨迹并启动单次扫描 |
| `IsSweepCompleteCore()` | 查询完成状态寄存器 |
| `ReadSpectrumCore()` | 读取并换算波长（nm）与功率（dBm），调用 `SpectrumProtocol.Trace(...)` 返回 |
| `ReadAnalysisCore(SpectrumAnalysisSettings)` | 读取分析文本并映射为 `SpectrumAnalysisResult` |

完成实现后在 `SpectrometerModel` 和 `SpectrometerFactory`（`SupportedModels`、`GetCapabilities`、`Create`、`ParseModel`）登记即可。

---

### 6.7 光谱仪常见问题排查（FAQ）

1. **为什么在循环里每次调用 `SweepWindowAsync` 或 `SetCenterWavelengthAsync`，不会反复执行 `*IDN?` 和初始化？**  
   `SpectrometerBase` 缓存了 `_identity`。只要连接保持 `Open` 且未经 `Close` / `Reconnect` / `Fault`，`EnsureInitializedCore()` 在首次成功后直接跳过初始化。
2. **为什么前面设置了 FP 模式，后面传 `new SpectrumSweepSettings { CenterWavelengthNm = 1551 }` 却切回了 DFB？**  
   因为 `SpectrumSweepSettings.Analysis` 默认值为 `new()`（`Dfb`）。增量调参时必须显式写 `Analysis = null`，或使用 `SetCenterWavelengthAsync`、`SweepWindowAsync`、`SpectrumSweepSettings.KeepCurrent`。
3. **扫描中途取消或超时后，为什么不能直接调 `Open()`？**  
   中途取消或超时可能使仪器残留响应或旧轨迹留在接收流中。基类会标记连接为 `Faulted` 并关闭旧 Socket；独立实例需 `await osa.ReconnectAsync()`，宿主环境下请从硬件配置页/运行时重连。
4. **给 `Ms9740` 传入 `LanOption` 为什么构造就报错？**  
   `MS9740` 网口采用 **VXI-11**（`VisaOption.FromVxi11(ip)`），不支持原始 TCP Socket。
5. **给 `Cy6362D` 设 `SmoothingEnabled = true` 为什么抛 `NotSupportedException`？**  
   对照 `CY6362D V1.0.4` 参考驱动，该型号已停用 `:SENSe:SETTing:SMOothing`，因此校验阶段显式拒绝。
6. **GPIB / VXI-11 提示找不到 DLL 或驱动不可用怎么办？**  
   核对：1) 已引用 `BarChip.Hardware.Visa.dll` 且输出目录含 `NationalInstruments.Common.dll` 与 `NationalInstruments.VisaNS.dll`；2) 本机已安装 NI-VISA 运行时；3) `VisaOption.ResourceName` 为完整资源字符串（如 `GPIB0::1::INSTR` 或 `TCPIP0::x.x.x.x::inst0::INSTR`）。

---

## 第七章 曲线图表接入、实时渲染与图片导出

### 7.1 两层图表身份与运行实例键

| 身份 | 配置/生成来源 | 作用与维护要点 |
| --- | --- | --- |
| 工位 GUID | 测试计划工位配置 | 通过 `AppContext.GetPlotTypes(stationId)` 查找本工位独立曲线库 |
| 曲线类型 `ConfigId` | 工位「曲线坐标」页面 | `PlotTypeDefinition` 身份，保存标题、轴、线型、外观与关联 `ActionIds` |
| `FlowActionAttribute.Id` | Action 作者声明 | `ActionIds` 关联目录 ID；同一 Action 关联多个类型时取曲线库首个 |
| `FlowNode.Id`、`ScanNumber`、`PointId` | 流程节点、循环扫描序号（从 1 起）、测点 | 通过 `OperationChartIdentity.Create(actionId, nodeId, scanNumber, pointId)` 合成唯一运行键 |
| `SourceKey` | Action 与曲线配置约定 | 数据列 `OperationCurveSeries.SourceKey` 必须与 `PlotSeriesDefinition.SourceKey` **严格区分大小写匹配** |
| `XAxisId` / `YAxisId` | 每条 Series 配置 | 指定该列渲染到哪条 X/Y 轴 |

> `RequiresCurve = true` 时，执行器在节点收尾前校验当前图表键确实已写入非空曲线数据，缺失直接走节点异常分支。每条曲线的 X/Y 必须等长、非空、全部为有限数值，`SourceKey` 必须字母起头并仅含字母、数字、`.`、`_`、`-`。

---

### 7.2 采样数据写入接口选型

| 采集场景 | 推荐写入接口（`OperationRunData`） | 生效范围与契约 |
| --- | --- | --- |
| 一次返回整段、共享同一 X 轴多条 Y | `RecordCurrentCurves(x, channels)` | 整体替换当前图（如 `I (mA)` 对 `V (V)` 与 `P (mW)`） |
| 各列采样率不同或物理 X 轴不同 | `RecordCurrentCurves(series)` | 每条 `OperationCurveSeries` 自带独立 X/Y 数组与 `SourceKey` |
| 逐点增量读回 | `AppendCurrentCurvePoint(sourceKey, x, y)` | 向当前图指定 Series 追加单点 |
| 分批/流式连续扫描 | `AppendCurrentCurvePoints(sourceKey, x, y)` 或多通道重载 `(x, channels)` | 批量原子追加；多通道版保证一次发布同一 X，不出现半组撕裂 |
| 采样前已提前捕获目标 `chartKey` | `RecordCurves(chartKey, series)` / `AppendCurvePoints(chartKey, ...)` | 确保在当前 Chip 生命周期完成并收齐后才离开节点 |
| 内置快捷图表源 | `RecordSpectrum(wavelength, intensity)` | 内置光谱键 `"intensity"`、LIV 功率键 `"po"`、IRVR 键 `OperationCurveSources.ReverseCurrent` |

---

### 7.3 三种典型写入完整代码示例

#### 1. 完整双通道 Action（`TwoChannelCurveAction`）

```csharp
using System.Threading;
using System.Threading.Tasks;
using BarChip.Flow.Operation;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction("example.two-channel-curve", "双通道曲线示例",
    RequiresCurve = true, Availability = FlowActionAvailability.Demonstration)]
public sealed class TwoChannelCurveAction : BaseAction
{
    public override string Name => "双通道曲线示例";

    public override Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var run = context.GetData<OperationRunData>();
        double[] currentMa = { 0, 10, 20 };
        var channels = new OperationCurveChannel[]
        {
            new("voltage", new[] { 0d, 1.1, 1.2 }),
            new("po", new[] { 0d, 1.8, 3.7 })
        };
        run.RecordCurrentCurves(currentMa, channels);
        return Task.CompletedTask;
    }
}
```

#### 2. 多物理 X 轴 / 不同采样率曲线

在曲线类型配置中添加轴 ID `x-wave`、`x-time`、`y-optical`、`y-temp`，将 `intensity` 绑到 `x-wave / y-optical`，将 `temperature` 绑到 `x-time / y-temp`：

```csharp
var run = context.GetData<OperationRunData>();
run.RecordCurrentCurves(new OperationCurveSeries[]
{
    new("光谱", wavelengthNm, spectrumDbm) { SourceKey = "intensity" },
    new("温度", elapsedSeconds, temperatureC) { SourceKey = "temperature" }
});
```

#### 3. 边采集边分批流式推送

```csharp
var run = context.GetData<OperationRunData>();
await foreach (var batch in ReadBatchesAsync(cancellationToken))
{
    await context.WaitIfPausedAsync(cancellationToken);
    cancellationToken.ThrowIfCancellationRequested();
    var currentMicroamps = batch.CurrentAmps.Select(value => value * 1_000_000d).ToArray();
    run.AppendCurrentCurvePoints("reverseCurrent", batch.VoltageVolts, currentMicroamps);
}
```

---

### 7.4 实时渲染链路、界面配置与 Action 外诊断图

```mermaid
flowchart LR
    A["Action 写入曲线"] --> B["OperationRunData 中的曲线与版本"]
    B --> C["100 ms 定时快照 CaptureCurveUpdate"]
    C --> D["ApplyChartPreview 更新对应图表 VM"]
    B --> E["测量 Capture 与 CommitAsync"]
    E --> F["RecordMeasurement 接收会话曲线快照"]
    F --> D
    D --> G["OperationChartGroupView 绑定 SelectedChart.Series"]
    G --> H["OperationPlot 调度绘制"]
    H --> I["ConfiguredPlotRenderer 按 SourceKey 与 X/Y 轴绘制"]
```

- **界面配置 4 步**：1) 编译带 `[FlowAction(..., RequiresCurve = true)]` 的 Action；2) 在工位流程图添加节点并设置 `ActionTimes` / 测点；3) 在 **计划配置 → 曲线坐标** 新建曲线类型并关联该 Action，按单位设好 X/Y 轴及对应 `SourceKey` 的 Series；4) 在「实例预览」核对实例生成并运行验证（光谱叠图样式通过测点 `PointId` 对应 `OverlapPointStyles`）。
- **Action 外显示诊断图（WPF ViewModel + XAML）**：用 `ObservableObject` 发布整包不可变快照集合，不要原地修改已绑定数组而不触发通知：

```csharp
// ViewModel 内（引用 BarChip.Flow.Operation）
private IReadOnlyList<OperationCurveSeries> _diagnosticSeries = Array.Empty<OperationCurveSeries>();

public IReadOnlyList<OperationCurveSeries> DiagnosticSeries
{
    get => _diagnosticSeries;
    private set => SetProperty(ref _diagnosticSeries, value);
}

private void ShowDiagnosticCurve(double[] timeSeconds, double[] voltageVolts)
{
    DiagnosticSeries = new[]
    {
        new OperationCurveSeries("读回电压", timeSeconds, voltageVolts)
        {
            SourceKey = "voltage"
        }.Snapshot()
    };
}
```

```xml
<!-- xmlns:uc="clr-namespace:BarChip.View.Uc" -->
<uc:OperationPlot
    Series="{Binding DiagnosticSeries}"
    XLabel="时间 (s)"
    YLabel="电压 (V)"
    UseBasicStyleWhenMissingConfiguration="True" />
```

---

### 7.5 离屏导出图表图片与图表排障

- **导出当前或指定图**：宿主要准备好 `ChartImageTargets` 与 `ChartImageExporter`；支持 `jpg` / `jpeg` / `png` / `bmp` / `webp` / `svg`，文件名扩展应与 `format` 一致：

```csharp
var run = context.GetData<OperationRunData>();
// 1) 在当前采集节点导出当前图
var saved = run.SaveChartImage(path, width: 1000, height: 600, format: "png");
// 2) 在后续专用导图节点按图名 / 节点名 / 扫描序号 / 测点名或显式 chartKey 导图：
// var savedNamed = run.SaveChartImage(chartName: "LIV曲线", path: path, nodeName: "LIV扫描", scanNumber: 1);
context.Log($"图表图片已保存到 {saved}");
```

| 现象 | 排查顺序 |
| --- | --- |
| 没有图标签 | 查工位计划、曲线类型 `ActionIds`、节点 Action 目录 ID、测点数量、流程图是否保存 |
| 有图但空白 | 查节点是否执行、是否仍在对应 Chip、运行键（节点/扫描/测点）、`SourceKey` 大小写、Series 可见性及轴范围 |
| 曲线数值偏差 1000 倍 | 核对仪表 SI 值（A/V）→ mA/μA 换算与坐标轴单位标题是否一致 |
| 导图提示重名或无数据 | 检查 `ChartImageTargets`，补充 `nodeName` / `scanNumber` / `pointName` 筛选，确保采集动作已完成 |

---

## 第八章 可选字段、测量集合、分档合格、CSV 与路径模板

> 本章反映简化后的最新元数据架构：字段 ID 统一直接使用 CLR 属性名，**`[DataField]` 仅需声明显示名与单位**，无需手动填写字符串 ID；逐点测量集合与工位测点来源通过强类型 **`MeasurementRegistry`** 集中配对，不再使用 `[ResultCollection]`、`[ResultGroup]` 或 `[PointSource]`。

### 8.1 极简 `[DataField]`、`MeasurementRegistry` 与字段分布地图

#### 1. `DataFieldAttribute` 契约

```csharp
[AttributeUsage(AttributeTargets.Property)]
public sealed class DataFieldAttribute(string displayName, string unit = "") : Attribute
{
    public string DisplayName { get; }          // 显示名称或资源键（必填）
    public string Unit { get; set; } = unit ?? ""; // 物理单位，可选
    public string? CsvHeader { get; set; }        // 默认 CSV 表头（省略时回退 DisplayName）
    public string DefaultHeader => CsvHeader ?? DisplayName;
    public bool UseInRules { get; set; } = true;  // 数值字段默认进入合格判定与分档规则候选
}
```

- **唯一字段身份**：`Property.Name`（例如 `CenterWavelength`、`Ith`、`Passed`、`Rank`）。
- **`UseInRules = false`**：适合只想在 CSV 模板和生产结果动态列展示、但不参与合格/分档数值比较的字段（非数值如 `bool?` / `string?` / `DateTime?` 自动仅用于展示与导出）。

#### 2. `MeasurementRegistry` 四套内置强类型测量集合
[MeasurementRegistry.cs](BarChip.Common/Models/MeasurementRegistry.cs) 将结果集合、点类型、工位点来源及模型复制/监听逻辑统一收口：

| 集合 ID / `SourceId` | 显示名 | 结果点类型（`ResultItem` 集合属性） | 工位点来源（`StationTestSettings`） | 特性说明 |
| --- | --- | --- | --- | --- |
| `LivScanResult.SourceId` (`"liv"`) | LIV | `LivScanResult`（`ResultItem.LivResults`） | `station.LivConditions`（按 `LivCondition.PointId` 投影） | 计算来源（`isComputed: true`），`Ith`/`IthPo` |
| `OsaPoint.SourceId` (`"osa"`) | 光谱点 | `OsaPoint`（`ResultItem.OsaPoints`） | `station.SpectralCondition?.ConditionItems` | 含 `CenterWavelength`、`PeakPower`、`SmSr` |
| `WavelengthDifferenceRule.SourceId` (`"osa-wavelength-difference"`) | 波长差规则 | `WavelengthDifferenceResult`（`ResultItem.WavelengthDifferences`） | `station.SpectralCondition?.WavelengthDifferenceRules` | 按两个光谱点 GUID 计算 `Delta` |
| `VfPoint.SourceId` (`"vf"`) | Vf电压 | `VfPoint`（`ResultItem.VfPoints`） | `station.LivConditions[*].Metering[Vf].ConditionItems` | 计算来源（`isComputed: true`），实现 `ICompensatedMeteringResult` |

每组 `LivCondition` 通过必填且唯一的 `PointId` 同时标识一份 LIV 结果；复制条件时会生成新的结果点标识。`LivScanAction.Index` 从 1 起对应 `LivConditions` 顺序，动作完成后调用 `RecordLivResult(condition, measurement)` 写入该条件对应的 `Ith` / `IthPo`。若需两份独立 LIV 结果，在工位建立两组 LIV 条件并由流程节点分别引用索引。LIV 结果测点由 `MeasurementRegistry` 从条件投影生成，避免把整个 `LivCondition` 当作结果点扫描而重复导出条件字段；Vf 仍从各组 LIV 的 `Metering[Vf]` 展开。

此结构要求计划中的每组 LIV 条件都保存 `PointId`。旧计划缺少该字段时会在加载校验阶段失败，需要删除旧计划文件并按新结构重建。型号复制中，`Ith` / `IthPo` 与 `VfPoint` 结果引用的分档、合格和 CSV 模板依赖均由 `ModelCopyModule.Liv` 承载，不会仅因规则引用 LIV 结果而要求复制流程模块。

#### 3. 各处字段应该声明在哪里

| 出现位置 | 声明位置与写法 | 实际值来源 |
| --- | --- | --- |
| **合格条件 / 分档指标树** | `ResultItem` 或已向 `MeasurementRegistry` 注册的结果点类型属性加 `[DataField]` | Action 或后处理填写；测点按 `MeasurementRegistry` 自动展开 |
| **CSV 文件级字段库** | `CsvFileInfo` 公共属性加 `[DataField]` | `OperationViewModel.CaptureCsvFileInfo` 或 `CsvExportAction` 赋值，可用于文件前奏和表格列 |
| **CSV Chip 公共字段库** | `CsvChipInfo` 公共属性加 `[DataField]` | 每颗 Chip 生成行快照时赋值 |
| **CSV 工位条件字段库** | `StationTestSettings` 标量、条件子对象或点配置类属性加 `[DataField]` | 启动冻结快照（由 `CsvTemplateConditionMetadata` 自动发现） |
| **CSV 工位结果字段库** | `ResultItem` 标量或 `MeasurementRegistry` 已注册点结果类属性加 `[DataField]` | 本轮对应工位 `ResultItem`（实测点数据自动序列化进数据库 `MeasurementData` JSON 列） |
| **生产结果动态测量列** | `OperationResultFieldCatalogue` 自动从 `ResultMetadata` + 工位测点展开 | 在首页「列设置」中按工位添加，`OperationResultRowViewModel` 自动投影 |

---

### 8.2 四类可选字段实操扩展教程

> 使用中英文资源键作为 `displayName` 时，请同步补充 `BarChip.Language` 的中英文资源。

#### 1. 文件公共字段：在 `CsvFileInfo` 新增轮次编号

```csharp
// BarChip.Common/Models/Csv/CsvFileInfo.cs
[DataField("轮次编号", CsvHeader = "TestRunId")]
public Guid? TestRunId { get; init; }
```

在 `CsvExportAction.ExportRoundAsync` 的 `fileInfo with { ... }` 加入 `TestRunId = run.Id,`，并在 `CsvTemplateCatalog.SampleFile` 加入 `TestRunId = Guid.Parse("c364f5ea-8d2a-453a-9a73-91579ea29719"),` 供设计器预览。

#### 2. Chip 公共字段：在 `CsvChipInfo` 新增芯片身份

```csharp
// BarChip.Common/Models/Csv/CsvChipInfo.cs
[DataField("芯片身份", CsvHeader = "ChipId")]
public string? ChipIdentity { get; init; }
```

在 `CsvExportAction.ExportRoundAsync` 的 `new CsvChipInfo { ... }` 中补充 `ChipIdentity = chip.ChipId`，并在 `CsvTemplateCatalog.CreateSampleRecords` 中赋值 `ChipIdentity = $"Sample-{chip:D2}"`。

#### 3. 工位条件字段：暴露测试配置给 CSV 模板

```csharp
// BarChip.Common/Models/Conditions/TemperatureCondition.cs（已接入示范）
[DataField("UiTargetTemperature", "°C")]
public double? TargetTemperature { get; set => SetProperty(ref field, value); } = 25;
```

条件类型及其嵌套对象的公开 `[DataField]` 会被 `CsvTemplateConditionMetadata.StationFields` / `PointFields(...)` 自动发现；若是逐点条件，把 `[DataField]` 加到实际点配置类（继承自 `PointConditionBase`）上即可。

#### 4. 工位实测字段：同时进入合格、分档、生产动态列与 CSV

在 `OsaPoint` 中直接新增属性并写入即可，无需额外配置（`OsaPoint` 已注册于 `MeasurementRegistry`，且数值随 `MeasurementPayload` 自动持久化为 `MeasurementData` JSON）：

```csharp
// BarChip.Common/Models/ResultItem.cs -> OsaPoint
[DataField("谱宽", "nm", CsvHeader = "SpectralWidth")]
public double? SpectralWidthNm { get; set; }
```

在采集 Action 中按当前点（或指定点）写入：

```csharp
var run = context.GetData<OperationRunData>();
run.RecordPoint(result => result.OsaPoints, new OsaPoint
{
    CenterWavelength = centerWavelengthNm,
    PeakPower = peakPowerDbm,
    SmSr = smsrDb,
    SpectralWidthNm = spectralWidthNm
});
```

- **结果写入 API 约定**：
  - `run.RecordLivResult(LivCondition condition, LivScanResult measurement)`：按 `condition.PointId` 绑定 LIV 结果；
  - `run.RecordLivResult(int livIndex, LivScanResult measurement)`：按从 1 开始的 LIV 条件序号绑定结果；
  - `run.RecordPoint(result => result.OsaPoints, dto)`（2 参数）：自动取 `run.CurrentPoint` 并由 `PointResultWriter` 校验来源与补偿；
  - `run.RecordPoint(result => result.VfPoints, point, new VfPoint { Voltage = rawVolts })`（3 参数）：单节点计算多个测点或不同计量项时显式指定 `MeasurementPoint`。对于实现了 `ICompensatedMeteringResult` 的 DTO（如 `VfPoint`），传入原始物理值，`PointResultWriter` 会自动按当前测点配置执行线性补偿并拦截 `NaN` / `Infinity`。

---

### 8.3 新增一套独立测量集合（4 步强类型注册完整教程）

下面演示新增「稳定时间 (`StabilityPoint`)」独立测量集合：

1. **定义点配置类与结果点类（`BarChip.Common/Models/`）**：
   ```csharp
   using System.ComponentModel.DataAnnotations;

   namespace BarChip.Common.Models;

   public sealed class StabilityPointCondition : PointConditionBase
   {
       private double _targetSeconds = 2;

       [Display(Name = "目标时间 (s)", Order = 1)]
       [Range(0, 3600)]
       [DataField("目标时间", "s", CsvHeader = "TargetSeconds")]
       public double TargetSeconds
       {
           get => _targetSeconds;
           set => Set(ref _targetSeconds, value);
       }
   }

   public sealed class StabilityPoint : ResultPointBase
   {
       public const string SourceId = "stability";

       [DataField("稳定时间", "s", CsvHeader = "SettlingTime")]
       public double? ElapsedSeconds { get; set; }
   }
   ```
2. **在 `StationTestSettings` 添加点配置集合**（无需特性）：
   ```csharp
   [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
   public ObservableCollection<StabilityPointCondition> StabilityPoints
   {
       get;
       set => SetProperty(ref field, value);
   } = new();
   ```
3. **在 `ResultItem` 添加结果集合属性**（标注 `[NotMapped, JsonIgnore]`，由 `MeasurementPayload` 统一持久化到数据库 `MeasurementData`）：
   ```csharp
   [NotMapped, JsonIgnore]
   public List<StabilityPoint> StabilityPoints { get; set; } = [];
   ```
4. **在 `MeasurementRegistry.BuildCollections()` 增加一条强类型配对注册**，并在 Action 声明 `[FlowAction(..., PointSource = StabilityPoint.SourceId)]`：
   ```csharp
   Create<StabilityPoint>(
       id: StabilityPoint.SourceId,
       displayName: "稳定时间",
       resultPropertyName: nameof(ResultItem.StabilityPoints),
       getResults: result => result.StabilityPoints,
       setResults: (result, items) => result.StabilityPoints = items,
       getPoints: station => station.StabilityPoints,
       conditionPath: nameof(StationTestSettings.StabilityPoints),
       sourcePropertyName: nameof(StationTestSettings.StabilityPoints),
       hasSourceData: station => station.StabilityPoints.Count > 0,
       copySource: (from, to) => to.StabilityPoints = [.. from.StabilityPoints],
       observe: (station, addObj, addCol) =>
       {
           addCol(station.StabilityPoints);
           foreach (var point in station.StabilityPoints) addObj(point);
       }),
   ```
   ```csharp
   // 业务 Action 内读取测点条件并写入结果
   var run = context.GetData<OperationRunData>();
   var point = run.CurrentPoint ?? throw new InvalidOperationException("缺少稳定时间测点。");
   var condition = point.Configuration<StabilityPointCondition>();
   // ...实测取得 double? elapsedSeconds
   run.RecordPoint(result => result.StabilityPoints,
       new StabilityPoint { ElapsedSeconds = elapsedSeconds });
   ```

> 验证清单：至少添加 2 个不同测点 → 改名或重排序验证 `PointId` 绑定不受影响 → 分别测试 `0`、缺测 `null`、重复写入覆盖、型号复制（`TestModelStore.CreateAsync`）与数据库落盘读回。

---

### 8.4 合格判定、分档规则与生产结果列

#### 1. 合格判定与分档对比

| 维度 | 合格判定 (`QualificationEvaluation`) | 分档规格 (`GradeEvaluation`) |
| --- | --- | --- |
| **区间语义** | 闭区间 **`[Min, Max]`**（含上下限）；全部规则通过才为 `true` | 半开区间 **`[Min, Max)`**；精确命中 1 档 → `Matched`，未命中 → `NG`，多档重叠 → `Conflict`，缺测/`NaN`/∞ → `InvalidResult` |
| **未配置规则** | 显式评价返回 `NotConfigured`，结论为 `null`，不覆盖流程写入的 `Passed` | 无启用分档则返回空明细 |
| **运行触发时机** | **仅当流程显式到达 `GradeChargeAction` 节点时**才执行并把合格结论并入 `ResultItem.Passed` | 每颗 Chip 正常完成工位路线后由执行器**自动计算**（编辑器试运行不计算），只写 `GradeDetails` / `Rank` 摘要，不改动 `Passed` |
| **指标定位键** | `GradeMetricTarget(MetricId, CollectionId, PointId)`；如 `liv/<PointId>/Ith`、`vf/<PointId>/Voltage`、`osa/<PointId>/CenterWavelength` | 同左 |

#### 2. 生产结果动态列与在 Action 外复算
- **生产结果动态列**：`OperationResultFieldCatalogue.StationFields` 自动从 `ResultMetadata` 与工位测点生成可选列；用户可在首页「列设置」勾选展示，`OperationResultRowViewModel` 从 `OperationChipMeasurement.Result` 投影（缺测显示 `"—"`）。
- **Action 外（诊断/追溯页）按当前规则复算**：

```csharp
// station 为当前 StationCondition，result 为待复算 ResultItem（或 ProductionResultStore.ResultsAsync 返回记录）
var metrics = QualificationService.Metrics(station);
var enabledMetrics = metrics.Where(metric =>
    station.Qualification.EnabledMetricKeys.Contains(metric.Key)).ToArray();
var qualification = QualificationService.Evaluate(station, result);
var gradeResults = ClassificationService.Evaluate(station, result);
```

---

### 8.5 CSV 模板工作台（v9）与 `FileOperation.Csv` 独立完整编程指南

#### 1. BarChip 工作台模板（`CsvTemplateDefinition` 版本 9）与报告数据入口
- 打开 **计划配置 → CSV 模板** 编辑表头、列序、小数精度（`0 ~ 12`）、分隔符与文件前奏（Preamble）。模板持久化版本号 **`CurrentVersion = 9`**（`kind = "bar-csv-resultitem-template"`），启动生产时通过 `CaptureSources` + `Compile()` 编译为 `FileOperation.Csv.CsvDocumentTemplate`。
- **表头组合规则**：支持 `prefix name condition`、`prefix condition name`、`name prefix condition` 等 6 种 `HeaderOrder` 与自定义 `HeaderJoiner`（如 `N_100mA_WL0`），只影响展示表头，不改变底层绑定。
- **文件前奏内置别名**：`bar.number` (`common|BarId`)、`bar.batch` (`common|Batch`)、`bar.operator` (`common|Tester`)、`bar.time` (`common|TestStartTime`)、`bar.model` (`common|ModelName`)、`chip.number` (`common|ChipNumber`)、`chip.slot` (`common|SlotNumber`)。
- **BarChip 完整文件导出代码**（构造 `CsvReportData` 后调用 `ICsvDocumentExport`）：

```csharp
using BarChip.Common.Models.Csv;
using BarChip.Flow.Export;
using FileOperation.Csv;

var file = new CsvFileInfo
{
    BarId = recordedBarNumber,
    Batch = recordedBatch,
    Tester = recordedTester,
    TestStartTime = recordedStartTime,
    ExportTime = DateTimeOffset.Now
};
var data = new CsvReportData(file, chipRecords); // chipRecords 为 CsvChipRecord(CsvChipInfo, IReadOnlyList<CsvStationResult>)
// templates: ICsvTemplateProvider（由 View 的 CsvTemplateStore 实现），exporter: ICsvDocumentExport
var template = await templates.LoadAsync(cancellationToken)
    ?? throw new InvalidOperationException("请先保存模板");
await exporter.ExportDocumentAsync(csvPath, template, data.Document, data.Rows, cancellationToken);
```

> `CsvExportAction`（`builtin.csv-export`）为 `IDeferredBarAction`：整根 Bar 完成后由 `CsvReportExporter` 先写本机 CSV（原子临时文件替换），再复制到可选服务器目录（若服务器复制失败抛出 `CsvReportServerCopyException`，但保留本机已生成文件）。

#### 2. `FileOperation.Csv` 独立使用 — 普通导出与聚合导出（`CsvExport`）

脱离 BarChip 独立项目引用 `FileOperation`（`using FileOperation.Csv;`）时，可用一个 JSON 文件配置列顺序、表头与反射属性路径（支持点分路径，如 `Result.Voltage`；对象可为业务类或匿名对象）。

**场景 A：普通导出 (`normal-export.json`)** — 不可包含 `"side": true`：

```json
{
  "items": [
    { "columnName": "Id", "propertyName": "Id" },
    { "columnName": "Name", "propertyName": "Name" },
    { "columnName": "Voltage", "propertyName": "Result.Voltage" }
  ]
}
```

```csharp
using FileOperation.Csv;

await new CsvExport().ExportAsync(
    filePath: @"D:\Export\normal.csv",
    configFilePath: @"D:\Configs\normal-export.json",
    records: new object?[]
    {
        new { Id = "BAR-001", Name = "Test Bar", Result = new { Voltage = 3.3m } },
        new { Id = "BAR-002", Name = "Second Bar", Result = new { Voltage = 3.5m } }
    });
// 输出:
// Id,Name,Voltage
// BAR-001,Test Bar,3.3
// BAR-002,Second Bar,3.5
```

**场景 B：Bar 聚合导出 (`bar-export.json`) + `prefix` + 运行时条件后缀 (`headerConditions`)**：

```json
{
  "splitChar": ",",
  "headerJoinChar": "_",
  "prefix": ["H", "N"],
  "items": [
    { "columnName": "Id", "propertyName": "Id" },
    { "columnName": "Tester", "propertyName": "Tester" },
    { "columnName": "a", "propertyName": "A", "side": true },
    { "columnName": "b", "propertyName": "B", "side": true },
    { "columnName": "Name", "propertyName": "Name" },
    { "columnName": "Addr", "propertyName": "Addr" },
    { "columnName": "c", "propertyName": "C", "side": true },
    { "columnName": "d", "propertyName": "D", "side": true }
  ]
}
```

- 前缀规则：`testResults[0]` 用 `H`，`testResults[1]` 用 `N`，超出前缀长度后的测试结果（`[2]`、`[3]`...）始终复用最后一个前缀 `N`。
- 运行时条件后缀：键格式为 `{结果下标}:{columnName}`（区分大小写，且仅作用于 `side: true` 的列；连接符沿用 `headerJoinChar`）：

```csharp
var headerConditions = new Dictionary<string, string?>
{
    ["0:a"] = "100mA",
    ["1:b"] = "200mA",
    ["2:a"] = "300mA",
    ["0:c"] = "50mA"
};

await new CsvExport().ExportAggregateAsync(
    filePath: @"D:\Export\bar.csv",
    configFilePath: @"D:\Configs\bar-export.json",
    commonData: new { Id = "BAR-001", Tester = "Tester-A", Name = "Test Bar", Addr = "A-01" },
    testResults: new object?[]
    {
        new { A = 1, B = 2, C = 21, D = 22 },
        new { A = 3, B = 4, C = 23, D = 24 },
        new { A = 11, B = 12, C = 31, D = 32 }
    },
    headerConditions: headerConditions);
```

- **批量聚合与追加写入规则**：多根 Bar 共享同一份 JSON 与表头时，构造 `CsvAggregateRecord(commonData, testResults)[]` 传入 `ExportAggregateAsync(..., records: rows)`（各条 `testResults` 数量须一致）。追加模式传 `new CsvWriteOptions { Append = true }`：要求新生成的完整表头与文件首行现有表头（含顺序和条件后缀）**逐列完全一致**，否则拒绝追加；文件统一采用 UTF-8 BOM + CSV 引号转义。

#### 3. `ICsvDocumentExport` 独立完整文件模板调用示例（说明行 + 空行 + 点位匹配）

当独立项目需要输出带顶部说明行（Preamble）并按稳定 `StationId` + `PointId` 取值（支持乱序、缺失工位留空、生成预览）时，直接使用 `ICsvDocumentExport`：

```json
{
  "Version": 1,
  "SplitChar": ",",
  "TestKeyPath": "StationId",
  "PreambleRows": [
    [
      { "Source": "Literal", "Text": "测试开始时间" },
      { "Source": "Document", "Path": "TestStartTime", "Format": "yyyy-MM-dd HH:mm:ss" }
    ],
    [
      { "Source": "Literal", "Text": "测试人员" },
      { "Source": "Document", "Path": "Tester" }
    ],
    []
  ],
  "Columns": [
    { "Header": "Bar编号", "Value": { "Source": "Document", "Path": "BarId" } },
    { "Header": "Chip编号", "Value": { "Source": "Common", "Path": "ChipNumber" } },
    { "Header": "H_Ith", "Value": { "Source": "Test", "TestKey": "11111111-1111-1111-1111-111111111111", "Path": "Result.Ith", "Format": "F3" } },
    { "Header": "N_Ith", "Value": { "Source": "Test", "TestKey": "22222222-2222-2222-2222-222222222222", "Path": "Result.Ith", "Format": "F3" } },
    { "Header": "H_PeakPower0", "Value": { "Source": "Test", "TestKey": "11111111-1111-1111-1111-111111111111", "CollectionPath": "Result.OsaPoints", "ItemKeyPath": "PointId", "ItemKey": "33333333-3333-3333-3333-333333333333", "Path": "PeakPower", "Format": "F2" } }
  ]
}
```

```csharp
using FileOperation.Csv;

var template = CsvDocumentJson.Deserialize(await File.ReadAllTextAsync(templatePath));
var h = Guid.Parse("11111111-1111-1111-1111-111111111111");
var n = Guid.Parse("22222222-2222-2222-2222-222222222222");

var documentData = new
{
    BarId = "BAR001",
    Tester = "张三",
    TestStartTime = new DateTime(2026, 10, 26, 9, 0, 0)
};

var records = new[]
{
    new CsvAggregateRecord(new { ChipNumber = 1 }, new object[]
    {
        new { StationId = n, Result = new { Ith = 12.48 } },
        new { StationId = h, Result = new { Ith = 12.35, OsaPoints = new[] { new { PointId = Guid.Parse("33333333-3333-3333-3333-333333333333"), PeakPower = -1.23 } } } }
    }),
    new CsvAggregateRecord(new { ChipNumber = 2 }, new object[]
    {
        new { StationId = h, Result = new { Ith = 12.41 } } // 缺失 N 工位时自动留空，不串列
    })
};

ICsvDocumentExport exporter = new CsvExport();
var preview = exporter.PreviewDocument(template, documentData, records);
await exporter.ExportDocumentAsync(csvPath, template, documentData, records, cancellationToken);
```

---

### 8.6 自定义文件路径模板全指南

在 **系统配置 → 数据存储** 右侧维护自定义路径模板（随 `DataStorageSettings.PathTemplates` 存入 `DataStorageSettings.json`）。点击「新增路径」或「设置」通过 `HomePage` 宿主打开面包屑编辑器。

#### 1. 占位符语法与内置字段分组（`FilePathFieldCatalog`）
- **语法**：`{{字段键}}` 或 `{{字段键:格式}}`，在第一个 `:` 处拆分，右侧作为 `IFormattable` 格式串（如 `yyyyMMdd`、`HHmmss`、`D2`/`D3`/`D4`）按 `InvariantCulture` 格式化，例如 `Chip_{{chip|ChipNumber:D3}}\POINT{{point|Index}}`。

| 分组 | 字段键示例 | 来源 |
| --- | --- | --- |
| Bar 信息 | `common\|BarId`、`common\|BarName`、`common\|Product`、`common\|Batch`、`common\|Wafer`、`common\|Tester`、`common\|ModelName`、`common\|ModelCode`、`common\|SoftwareVersion` | `CsvFileInfo` 带 `[DataField]` 属性 |
| 时间 | `common\|TestStartTime`、`common\|TestEndTime`、`common\|ExportTime` | `CsvFileInfo` 时间属性（默认 `yyyyMMdd`） |
| 工位 | `station\|Name`、`station\|Prefix` | `OperationRunData` / `IStationRuntimeSettings` |
| Chip 信息 | `chip\|ChipNumber`、`chip\|SlotNumber` | `CsvChipInfo` 与 `OperationRunData` |
| 测点与扫描 | `point\|Index`、`point\|Order`、`point\|Name`、`run\|ScanNumber`、`run\|ActionIndex` | `OperationRunData.CurrentPoint`、`ScanNumber` 与动作参数 `Index` |

- **校验规则**：Key 必填唯一（`<= 64` 字符，允许字母/数字/`_`/`-`/`.`）；静态层文字不能含 `\ / : * ? " < > |` 或 Windows 保留设备名（`CON`、`NUL`、`COM1`–`COM9` 等）；扩展名须为空或以 `.` 开头（支持 `.tar.gz`）；支持设置空值替代（默认 `Unknown`）、非法字符替换符（默认 `_`）与文件冲突策略（覆盖 / 追加序号 / 追加时间戳）。

#### 2. 后台按 Key 解析路径的 3 种方式

```csharp
// 1. 在原生 Action 中调用（可读 Liv/Ea/Soa 的 actionIndex，并支持 TryResolveFilePath / FindFilePathTemplate）
var filePath = context.ResolveFilePath("osa_raw", actionIndex: Index, ensureDirectory: true);
// 可选传入自定义覆盖变量：extras: new Dictionary<string, object?> { ["..."] = ... }

// 2. 在 C# 流程脚本中调用（FlowScriptGlobals 内置）
var scriptPath = ResolveFilePath("liv_raw", actionIndex: 1, ensureDirectory: true);

// 3. 在后台服务中注入 IFilePathTemplateService（App.xaml.cs 已注册为单例）
public sealed class CustomRawExporter(IFilePathTemplateService pathService)
{
    public Task<string> ResolveAsync(OperationRunData data, CancellationToken ct)
        => pathService.ResolveAsync("liv_raw", data, actionIndex: 1, ensureDirectory: true, cancellationToken: ct);
}
```

> 扩展运行时路径字段：Bar/Chip 属性在 `CsvFileInfo` / `CsvChipInfo` 加 `[DataField]` 即可；工位/测点/流程级变量则在 `FilePathFieldCatalog.BuildAll` 与 `OperationRunData.BuildPathValues` 中成对登记。

---

### 8.7 字段、分档与 CSV 排障速查

| 症状 | 优先检查位置 |
| --- | --- |
| 合格或分档树无指标 | `ResultMetadata` 是否发现数值字段，点类型是否已在 `MeasurementRegistry.Collections` 注册配对 |
| 规则下拉里没有该项 | 是否在对应规则页勾选该指标进入 `EnabledMetricKeys`；规则是否绑到了已删除旧 `PointId` |
| 运行后规则值缺失 | 采集动作是否运行、是否调用 `RecordPoint`/`RecordLivResult`、`PointId` 是否匹配、`GradeChargeAction` 是否早于采集 |
| CSV 字段库看不到新字段 | 清空搜索过滤，核对 `CsvFileInfo` / `CsvChipInfo` / 条件 / `ResultItem` 四类标注与当前模板版本号（`v9`） |
| 预览有值而生产文件空白 | 区分 `CsvTemplateCatalog.Sample*` 与生产赋值（`CaptureCsvFileInfo`、`CsvExportAction`、`Result`），排查 `ResolveDocumentValue` 的工位 ID、点 `PointId` 与属性路径 |
| 模板选了但首页没动态列 | 检查首页「列设置」是否已添加该工位对应列 |
| 已过 CSV 节点但没生成文件 | 确认是 Bar 级延迟导出且整根 Bar 已完整完成，核对「数据存储」本机/服务器目录与任务日志 |

---

## 第九章 生产运行、BarChip.Data 多数据库与运行排查

### 9.1 生产预检、多工位调度与安全关闭

#### 1. 启动预检与执行契约
1. **启动前预检（`OperationViewModel.Run`）**：校验用户权限（如 `Test.Operation.Stations`）、料盒规格、计划/工位启用状态，捕获冻结配置快照、曲线配置与 CSV 模板，然后执行预检总流程。
2. **总流程默认顺序**：`开始 → 硬件连接 → 温度检测 → 组织启动 → 结束`。温度节点跳过非温控工位，对启用温控的工位检查实测值是否在 `[TargetTemperature + LowerTolerance, TargetTemperature + UpperTolerance]` 闭区间内。总流程返回 `Completed` 才创建正式生产轮次。
3. **禁用节点与动作状态**：
   - `FlowNode.IsEnabled() == false`：直接从正常出口跳过（`Skipped`），不实例化 Action、不编译脚本、不查曲线；
   - `FlowActionAttribute.Availability`：`Production`（可正式生产）、`Demonstration`（正常开始可执行，内部可用模拟或开关实机）、`Unimplemented`（生产入口始终拒绝，编辑器试运行仍可调试）。

#### 2. 多工位执行模式与整线物料交接（`LineMaterialService`）

| 模式 | 任务组织 | 物料与并发行为 |
| --- | --- | --- |
| **工位独立** | 每个工位独立轮次与任务作用域，可按工位启停/暂停 | 不同工位可同时运行；共享实体设备由 `HardwareRuntimeService` 按租约串行排队，信号协作共用同一 `FlowSignalSession` |
| **依次测试** | 多根 Bar 按启用工位顺序流水测试，整线共用同一个 `TestRunId` | 预检前校验 `ILineMaterialController` 已绑定；首工位上料 → 测完等待下一工位空位 → 转料 → 末工位下料结束轮次 |

- **两次确认转料机制**：`ProductionLineScheduler` 调用 `ILineMaterialController.TransferAsync` 时，驱动在**源工位刚腾空**时立即回调 `sourceCleared`（释放源工位以接下一根 Bar），等到**目标工位实际到位**后再完成 `Task`。`LineMaterial(BarId, TestRunId, Magazine, SlotNumber)` 同时携带 `MagazinePosition`（`Row`、`Column`，从左上角 1 起）供上下料机械手定位源料盒。

#### 3. 优雅停止与退出保护（`RunCoordinator.Shared`）
所有生产任务、试运行与手动设备连接操作均登记到 `RunCoordinator.Shared`。主窗口关闭（或 `Alt+F4`）经过 `Closing` 保护：拒绝新任务 → 发送取消令牌 → 保持 Dispatcher 运转等待全部已登记任务完成设备关断、数据库提交与 CSV 导出收尾 → 按顺序释放硬件、数据库、权限与日志。

#### 4. 工位手动测试后的 Chip 曲线回看
工位卡片手动测试使用输入的 BarNo 和 ChipNo 创建独立结果对象，不依赖或修改右侧料盒选择。测量结果进入结果表、曲线快照和 Chip 判定；完成后 Chip 条切换到该手动结果，点击 Chip 可继续回看对应曲线。手动测试轮次保留内部统计排除标记，生产统计始终只纳入自动测试轮次。

---

### 9.2 生产轮次生命周期、良率统计与保留策略

#### 1. SQLite 双核心表与状态流转
默认生产数据库为 `%LOCALAPPDATA%\Pss\Storage\ProductionRecords-v3.db`（由 [ProductionResultStore.cs](BarChip.Flow/Operation/ProductionResultStore.cs) 管理）：

| 表名 | 核心内容 |
| --- | --- |
| `BarTestRuns` | `TestRunId`、Bar 身份、配置 JSON 快照与 SHA-256、模拟标识（`Simulation`）、操作员、起止时间、状态（`BarTestRunState`）与复测来源 `RetestOfRunId` |
| `TestResult` | 每颗 Chip × 工位记录：`TestRunId`、`StationId`、`BarId`、`ChipId`、`ChipNumber`、`Passed`、`Rank`、`GradeDetails`（结构化 JSON）、`MeasurementData`（标准属性名序列化的可扩展集合及判定明细 JSON） |

- 每颗 Chip 在当前工位完成后立即提交 `TestResult`（使用相同主键身份最多重试 3 次，且完成测量的提交不受停止令牌中断）；
- 整体结束调用 `FinishAsync` 校验预期 Chip × 工位齐备后置为 `Completed`；进程意外崩溃遗留的 `Running` 轮次在下次初始化自动标为 `Interrupted`（保留已提交结果，不自动续测）。

#### 2. 良率统计与数据自动清理
- **`ProductionResultStore.QueryStatisticsAsync`（`ProductionStatisticsFilter`）**：按日期范围（归属轮次开始日）和模糊 `BarNo` 筛选正式轮次，再按实物 Bar 与运行范围选取**最新完整轮次**（部分复测不覆盖历史完整轮次良率）。手动测试轮次始终排除。任意启用工位 `false` 计 NG，全工位 `true` 计 OK，缺项计未判定；同时输出仅统计 OK 芯片的分档明细 **`OkGrades`**（各档总和严格等于 OK 总数）。
- **过期清理**：`DataStorageSettings.ProductionRetentionDays`（默认 `90` 天，`0` 永久保留，`1 ~ 3650` 天按天保留），由 `PurgeExpiredAsync` 按每批 200 轮分批事务清理过期非 `Running` 轮次与关联 `TestResult`。

#### 3. 代码读取轮次结果与数据库 SQL 查询示例

```csharp
// 1) 在业务/追溯服务中注入 ProductionResultStore 读取结果
var results = await store.ResultsAsync(runId, cancellationToken);
var chip = results.SingleOrDefault(record =>
    record.StationId == stationId && record.ChipNumber == chipNumber);
var ithMa = chip?.LivResults.FirstOrDefault()?.Ith;
```

```sql
-- 2) 直接用 SQLite 工具查询单轮单颗 Chip 在各工位的记录
-- MeasurementData JSON 使用标准属性名序列化（如 liv / osa 集合中的 PointId、Ith、CenterWavelength）
SELECT r.StationId, r.StationName, r.ChipNumber, r.TestTime,
       r.Passed, r.Rank, r.MeasurementData, run.State
FROM TestResult AS r
JOIN BarTestRuns AS run ON run.Id = r.TestRunId
WHERE r.TestRunId = :run_id AND r.ChipId = :chip_id
ORDER BY r.TestTime, r.StationId;
```

---

### 9.3 `BarChip.Data` 多数据库存储完整编程指南

`BarChip.Data` 基于 `SqlSugarCore`（SQLite / SQL Server / Oracle）与 `LiteDB` 提供统一泛型持久化接口 `IDataService`；业务代码只依赖 `BarChip.Data.Abstractions`。

#### 1. 在宿主 DI 内注入使用与多连接消歧

```csharp
using BarChip.Common.Models;
using BarChip.Data.Abstractions;

public sealed class CustomTraceabilityService
{
    private readonly IDataService _sqlite;
    private readonly IDataService _archive;

    public CustomTraceabilityService(IDatabaseServiceFactory factory)
    {
        // 单连接按 Provider 选择；同类型存在多个连接时传连接名消歧（不区分大小写）
        _sqlite = factory.Create(DatabaseProvider.SQLite, "LocalSqlite");
        _archive = factory.Create(DatabaseProvider.SQLite, "ArchiveSqlite");
        // 其他库：factory.Create(DatabaseProvider.LiteDB / SqlServer / Oracle)
        // 默认库（仅主动调用时）：factory.CreateDefault()
    }

    public async Task SaveSnapshotAsync(ResultItem resultItem, CancellationToken ct = default)
    {
        await _sqlite.EnsureEntityAsync<ResultItem>(); // 首次部署按需建表/索引一次即可
        await _sqlite.InsertAsync(resultItem.Snapshot(), ct);
    }
}
```

#### 2. 脱离容器的独立控制台 / 工具调用

```csharp
using BarChip.Common.Models;
using BarChip.Data;
using BarChip.Data.Abstractions;

using var factory = new DatabaseServiceFactory(DatabaseConfiguration.Load());
IDataService data = factory.Create(DatabaseProvider.SQLite);
await data.EnsureEntityAsync<ResultItem>();
await data.InsertAsync(resultItem.Snapshot());
```

> 应用在启动时按单实例生命周期持有并释放 `DatabaseServiceFactory`，业务层绝对不要释放注入的 `factory` 或共享 `IDataService`；每次数据操作内部按需打开并在结束时释放会话（LiteDB 由实例保持连接至退出，同一文件严禁被多个连接同时指向）。

#### 3. 完整 `database.json` 四库配置与环境变量覆盖
源文件位于 `BarChip.App/database.json`（原生 WPF 可在 **系统设置 → 数据配置** 可视化增删改、测试与备份）：

```json
{
  "Database": {
    "DefaultConnection": "LocalSqlite",
    "Connections": {
      "LocalSqlite": {
        "Provider": "SQLite",
        "ConnectionString": "Data Source=%LOCALAPPDATA%\\Pss\\Storage\\ProductionRecords-v2.db",
        "CommandTimeoutSeconds": 30
      },
      "LocalLite": {
        "Provider": "LiteDB",
        "ConnectionString": "Filename=%LOCALAPPDATA%\\Pss\\Storage\\Results.litedb;Connection=Direct"
      },
      "FactorySql": {
        "Provider": "SqlServer",
        "ConnectionString": "Server=YOUR_SERVER;Database=YOUR_DATABASE;Integrated Security=True;Encrypt=True"
      },
      "FactoryOracle": {
        "Provider": "Oracle",
        "ConnectionString": "Data Source=YOUR_HOST:1521/YOUR_SERVICE;User Id=YOUR_USER;Password=REPLACE_VIA_ENVIRONMENT"
      }
    }
  }
}
```

- **环境变量覆盖**（优先级高于文件，适合注入生产密钥而不进仓库）：
  ```powershell
  $env:PSS_BAR_Database__DefaultConnection = 'LocalLite'
  $env:PSS_BAR_Database__Connections__FactoryOracle__ConnectionString = 'Data Source=HOST:1521/SERVICE;User Id=USER;Password=YOUR_PASSWORD'
  ```

#### 4. CRUD、`QuerySpec<T>`、部分列投影与流式访问（全有对应同步版本）

```csharp
// 1. 按主键查询（类型必须匹配实体 [Key]，如 ResultItem 为 Guid）
ResultItem? stored = await data.GetByIdAsync<ResultItem>(id);

// 2. 分页筛选查询（支持普通字段比较、&& / || / !、空值、常量集合 Contains、单字段排序）
var page = await data.QueryAsync(new QuerySpec<ResultItem>
{
    Predicate = item => item.ChipNumber >= 10,
    OrderBy = item => item.ChipNumber,
    Descending = true,
    Offset = 0,
    Limit = 50,
    // SelectFields 可让关系库仅查声明列、LiteDB 仅投影指定字段（只读场景大幅减负）
    SelectFields = item => new ResultItem { Id = item.Id, ChipNumber = item.ChipNumber, Passed = item.Passed }
});

// 3. 计数 / 更新 / 部分列条件更新 / 删除 / 批量事务写入（内部按 200 条分块，单批任一失败全回滚）
long count = await data.CountAsync<ResultItem>(item => item.ChipNumber > 20);
bool updated = await data.UpdateAsync(snapshot); // 不存在返回 false，JSON 更新须读取改完后用 UpdateAsync
int changed = await data.UpdateWhereAsync<ResultItem>(
    item => item.Id == id,
    item => new ResultItem { Rank = "A" }); // UpdateWhere 仅改普通字段，不可改主键或 JSON 列
bool deleted = await data.DeleteAsync<ResultItem>(id);
await data.InsertManyAsync(snapshots);

// 4. 大数据流式遍历（工作线程同步回调，严禁在回调内切 UI 控件、async 或嵌套请求同一 IDataService）
await data.VisitAsync(
    new QuerySpec<ResultItem> { Predicate = item => item.ChipNumber >= 10 },
    item => WriteToExport(item));
```

> 查询边界提醒：不支持 `.Contains()` 字符串模糊以外的复杂字符串函数、JSON 内部属性过滤、导航属性或跨表关联；不支持的表达式直接抛出 `UnsupportedQueryException`，绝不偷偷全表拉进内存。

#### 5. 公共实体特性（`BarChip.Data.Abstractions` & DataAnnotations）

| 特性 | 行为与约束 |
| --- | --- |
| `[Table("Name")]` | 关系表或 LiteDB 集合名，缺省取类名 |
| `[Key]` | 必须且仅有一个（`Guid` / `string` / `int` / `long`，不支持复合或自增主键，字符串主键上限 128） |
| `[Column("Name")]` | 字段列名（LiteDB 主键固定映射 `_id`） |
| `[NotMapped]` | 忽略临时、计算或由 `MeasurementPayload` 承载集合的属性 |
| `[Required]` / `[MaxLength(n)]` | 写入前统一校验与建表（普通字符串默认上限 2000） |
| `[DatabaseIndex(Unique = true)]` | 普通非 JSON 属性单字段索引 |
| `[JsonColumn]` | 数组、列表、字典或嵌套对象整体序列化保存与还原（按声明类型反序列化，不参与排序与查询） |
| `[TextColumn]` | 长字符串原样存为 `TEXT` / `nvarchar(max)` / `NCLOB`，不设索引或主键 |

> 注意：`DateTime` / `DateTimeOffset` 统一按 UTC ticks 落盘、读出为 UTC；`EnsureEntityAsync` 只新建缺失表/索引并核对已有表字段/主键，不自动删除或迁移旧列。

#### 6. 多操作同一连接显式事务

```csharp
await data.ExecuteAsync(session =>
{
    var results = session.GetRepository<ResultItem>();
    results.Insert(firstResult);
    results.Insert(secondResult);
    return true;
}, transaction: true);
```

- 同一 `session` 获取的不同实体仓储共享同一事务连接；仓储**严禁**带出回调、跨线程、使用 `async` 或在回调内嵌套调用 `data` / `factory`；DDL 必须在事务外提前完成。

---

### 9.4 生产、硬件与日志运行综合排障表

| 现象 | 优先定位顺序 |
| --- | --- |
| **启动按钮不可点击** | 检查登录权限（`Test.Operation.Stations`）、计划与工位是否启用、料盒与 Bar 是否齐全、当前配置是否有未保存修改、任务是否已在运行（断点 `CanStart` / `CanStartStation`） |
| **总流程 preflight 拒绝** | 查看预检日志；确认硬件目录设备是否已连接、温控工位是否已绑定且实测温度在允许公差窗口内、预检节点正常/不满足出口连线 |
| **找不到设备或同类多台报错** | 在**当前启动的计划**中核对对应工位的绑定 Key 大小写、`StationDeviceKinds`、实体 `DeviceId`，双路/多台场景改用按 Key 的 `AcquireAsync(context, StationDeviceRequest[])` |
| **物理已连接但首次读取失败** | 核对驱动 `[HardwareModel]` 注册、`SupportedConnectionModes`、量程档位 `Verified=true` 校验（`TryToRangeRequest`）以及设备 `TraceHandler` 日志 |
| **流程卡死或超时** | 区分卡在设备租约排队还是工位信号等待：查物理 `DeviceId` 占用日志是否存在嵌套/未释放租约；信号卡死查目标工位是否运行、是否消耗了信号许可及分支路线 |
| **点击停止后仍有少量日志输出** | 属于正常优雅退尾：已完成测量的硬件关断确认（`DisableOutput`）和当颗 Chip 的 `TestResult` 数据库提交不受停止打断 |
| **CSV 服务器复制失败** | 从错误/运行日志获取本机已生成路径（已正常保留），核对服务器路径、网络连通性与写入权限 |
| **日志查询页空白** | 核对运行目录 `log.json` 中的 `File` 输出路径、是否启用 JSON 行格式以及查询界面筛选日期范围 |
