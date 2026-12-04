# BarChip / PSS BAR

面向 Bar 芯片测试的 WPF 工业桌面软件，提供测试计划、工位条件、流程图、硬件配置、曲线、结果展示、CSV 模板、账号权限和主题语言切换。

开发、接线调试与维护请查阅 [BarChip 开发与编程手册](manual/BarChip开发编程手册.md)。手册覆盖启动与生产时序、Action 内外的参数读取、现有设备接口、图表供数，以及分档、合格性与 CSV 字段接入。

首次了解项目请阅读 [综合技术说明](PROJECT_GUIDE.md)，其中说明技术框架、曲线与来源的配置关系、流程图执行原理、模板编译和数据绑定。模块依赖图见 [软件结构图](SOFTWARE_ARCHITECTURE.md)。

新增或移动文件时参照 [目录职责与依赖约定](FILE_LAYOUT.md)：Flow 承担流程与生产执行，View 承担 WPF 展示与宿主适配，文件目录与命名空间保持一致。

## 运行与扩展

- **读取硬件、参数和结果。** 生产启动时，`PrepareStation` 为每个工位准备一次点位和判定规则，同一任务的多根 Bar 复用工位快照及规则。Action 通过 `OperationRunData` 访问测试条件、当前测点和结果。脚本直接使用 `Run.Settings`、`Run.CurrentPoint`、`Run.Result` 和 `AcquireDevicesAsync`。LIV、EA 和 SOA 条件按页签顺序保存，节点按从 1 开始的索引取用。见 [运行参数接入说明](BarChip.Flow/运行参数接入说明.md)。
- **把实测字段接入 CSV、生产结果列和判定。** 在结果属性上加 `[DataField]`，在采集 Action 中写入结果。CSV 和生产结果列共用字段声明，数值实测字段默认也进入合格判断和分档候选。配置值和报告公共字段同样使用 `[DataField]` 进入 CSV 字段库。见 [字段接入手册](manual/编程手册/09-分档合格与CSV字段接入.md)。
- **新增一组测点。** 用 `[PointSource]` 和 `[ResultCollection]` 声明配置与结果，以来源 ID 和 `PointId` 关联。Vf 和光谱波长差是现有示例。见 [测量集合接入](BarChip.View/测量集合声明式接入方案.md)。

## 技术与开发环境

- 应用及 UI：`net6.0-windows`，WPF、Prism/DryIoc 8.1.97、HandyControl 3.5.1、CommunityToolkit.Mvvm 8.4.2。
- 曲线：ScottPlot.WPF 5.0.55。流程画布：Nodify 7.3.0。脚本编辑：WebView2 + Monaco，执行：Roslyn Scripting。
- 文件与数据：Newtonsoft.Json、项目自身的 CSV 实现、SqlSugar、LiteDB。日志使用 Serilog。
- `FlowEngine`、`TcpCommunication` 面向 `netstandard2.0`，其余基础类库主要为 `net6.0`。主程序为 Windows x64。
- 仓库使用 .NET SDK 9.0.317（兼容 VS 2022）及现有预览语法；使用 `./build.ps1` 构建。运行需要 .NET 6 Windows Desktop Runtime（x64）。真实仪器另需匹配的 NI VISA 等驱动；脚本编辑窗口需要 WebView2 Runtime。

SDK 与语言版本分别固定在 `global.json`、`Directory.Build.props`，包版本集中在 `Directory.Packages.props`。SDK 9 只提供编译工具，不会把项目目标改成 .NET 9；目标框架保持原来的 .NET 6 与 `netstandard2.0`，可使用 VS 2022 17.14 构建。切换框架后，应在已打开的 VS 中重新加载解决方案。

## 项目与文档索引

| 项目 | 职责与说明 |
| --- | --- |
| [BarChip.App](BarChip.App/README.md) | 程序入口、容器注册、登录、资源和生命周期 |
| [BarChip.View](BarChip.View/README.md) | 页面、视图模型、业务编排、型号与草稿管理 |
| [BarChip.Common](BarChip.Common/README.md) | 测试条件、测量点和结果模型、字段元数据、合格判定与分档 |
| [BarChip.Flow](BarChip.Flow/README.md) | Action、流程图、脚本、工位执行和曲线数据 |
| [FlowEngine](FlowEngine/README.md) | 顺序执行、运行上下文、暂停、停止和日志 |
| [BarChip.Hardware.Abstractions](BarChip.Hardware.Abstractions/README.md) | 工位设备绑定、设备租约和驱动契约 |
| [BarChip.Hardware](BarChip.Hardware/README.md) | 设备连接、驱动工厂、占用与租约释放 |
| [BarChip.Hardware.Core](BarChip.Hardware.Core/README.md) | TCP、串口通信和仪表驱动基类 |
| [BarChip.Switches](BarChip.Switches/开关设备接入与使用.md) | 光开关、电开关接口和型号接入 |
| [Instrument](Instrument/README.md) | 源表、万用表、TCP/VISA、档位能力和单位 |
| [Spectrometer](Spectrometer/README.md) | 光谱仪接口、原始数据及计算结果 |
| [TcpCommunication](TcpCommunication/README.md) | 有序请求队列、长度前缀 JSON 帧与取消重连 |
| [FileOperation](FileOperation/README.md) | 本地 JSON、INI、CSV 列配置及文件模板 |
| [BarChip.Data.Abstractions](BarChip.Data.Abstractions/README.md) | 数据库工厂、固定连接服务、仓储与查询契约 |
| [BarChip.Data](BarChip.Data/README.md) | SQLite、SQL Server、Oracle、LiteDB 的统一实现 |
| [BarChip.PermissionControl](BarChip.PermissionControl/README.md) | 用户、角色、权限目录、认证和 LiteDB 存储 |
| [BarChip.Share](BarChip.Share/README.md) | 共享控件、样式、图标和主题资源 |
| [BarChip.Language](BarChip.Language/README.md) | 中英文资源与语言切换 |
| [WinApi](WinApi/README.md) | Windows API 生成配置 |

当前解决方案没有 `BarChip.Core` 或 `BarChip.File` 项目；相关职责分别由流程/硬件模块和 `FileOperation` 承担。

## 启动与配置

入口是 `BarChip.App/App.xaml.cs`。应用初始化主题及语言，注册日志、数据库工厂、硬件、权限和按需导航模块，完成登录后显示首页。导航注册在 `BarChip.View/Profiles/NavigationModules.cs`，主菜单在 `BarChip.View/Settings/menus.json`。

权限库使用 LiteDB；空库的管理员账号为 `admin`，首次启动设置管理员密码，或读取 `PSS_BAR_ADMIN_PASSWORD`（至少 8 字符），无固定默认密码。`ApplicationPermissions` 注册业务权限目录，`PermissionSession` 为菜单、导航及命令提供统一鉴权。

本地参数默认保存到 `%LOCALAPPDATA%/Pss/Storage`。`TestPlans` 保存计划 JSON 和当前计划选择，每个计划文件包含测试参数、工位曲线及 CSV 模板。文件结构见[测试计划说明](BarChip.View/测试型号配置说明.md)。

生产结果按 Chip 和工位逐条提交到 SQLite。轮次计划保存在 `BarTestRuns`，测量结果保存在 `TestResult`，良率采用最新完整轮次。执行和维护约定见 [生产运行与追溯](BarChip.Flow/生产运行与追溯.md)。

## 构建与验证

```powershell
dotnet restore .\BarChip.sln
dotnet build .\BarChip.sln --no-restore
```

应用或 Visual Studio 占用输出文件时，可以使用 SDK 的独立产物目录：

```powershell
dotnet build .\BarChip.sln --artifacts-path "$env:TEMP\BarChip-verify"
```

解决方案包含 19 个应用和业务类库项目。扩展验证使用仓库外临时程序或流程试运行。

日常修改后构建解决方案；涉及界面、配置和导出行为时，按对应模块文档在开发环境中检查。回归使用仓库外临时验证程序，完成后清理，不新增测试项目。业务中的芯片测试、测试计划、流程试运行等功能继续保留。

如需修改 Monaco 网页资源，在 `BarChip.View/FlowEditorWeb` 执行 `npm ci`、`npm run build`。普通 XAML、C# 和 Markdown 修改不需要重建前端资源。

## 开发约定与专题入口

- [新增字段、测量点和报告绑定](PROJECT_GUIDE.md#10-新增字段与测量点)
- [新增 Action、配置曲线和批量写入](PROJECT_GUIDE.md#11-新增-action-并接入曲线)
- [Action 的参数、设备、脚本和图片接口](PROJECT_GUIDE.md#12-action-读取参数申请设备和保存图片)

视图按元素与属性分行，使用四空格缩进。每个业务页面设置指向实际 ViewModel 的 `d:DataContext`，并显式设置 `IsDesignTimeCreatable=False`；设计器需要的绑定类型不应触发真实设备或文件初始化。通用对话框宿主使用 `Models/DialogHostDesignModel`。

方法、构造函数及模型属性使用简洁中文 XML 注释。方法说明用途，`param` 解释输入，`returns` 解释结果；复杂设计和异常约束放入相应文档。不要用重复实现细节的长篇 `remarks`、`exception` 淹没方法声明。

新增页面应接入 Prism 模块、菜单权限、语言资源和统一样式。主题配色使用动态资源，业务颜色与主题颜色分别管理。

- [曲线及数据来源接入](BarChip.View/新增图表类型接入说明.md)
- [CSV 文件模板与公共来源](FileOperation/Csv/DOCUMENT_TEMPLATE.md)
- [合格判定与分档 Action](BarChip.View/合格条件与分档Action接入说明.md)
- [分档指标与集合来源扩展](BarChip.View/分档扩展与集合来源接入说明.md)
- [工位硬件配置](BarChip.View/硬件配置说明.md)
- [系统校准](BarChip.View/系统校准页面说明.md)
- [资源字典组织](BarChip.View/Resources/README.md)
- [主题颜色](主题颜色使用说明.md)
- [权限业务接入](BarChip.PermissionControl/INTEGRATION.zh-CN.md)
- [MatrixGrid 控件](BarChip.View/Uc/UcMatrix/MatrixGrid.md)

当前测试算法的完成范围、生产列表导出与模板导出的区别见综合说明，避免将配置能力误认为完整设备采集能力。
