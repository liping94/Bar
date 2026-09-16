# BarChip 软件功能结构图

本文档只描述当前项目的功能模块、模块关系、程序运行流程和业务功能接入方式。

## 1. 软件结构图

```mermaid
flowchart TB
    App["BarChip.App<br/> 应用入口"]
    View["BarChip.View<br/>界面与业务编排"]
    Permission["BarChip.PermissionControl<br/>登录、用户、角色、权限"]
    Flow["FlowEngine<br/>流程执行引擎"]
    Action["业务 Action<br/>具体测试步骤"]
    Tcp["TcpCommunication<br/>TCP 设备/运动控制通讯"]
    Spectrometer["Spectrometer<br/>光谱仪接入"]
    Instrument["Instrument<br/>仪表接入"]
    File["FileOperation<br/>本地参数、INI、CSV"]
    Language["BarChip.Language<br/>中英文切换"]
    Share["BarChip.Share<br/>主题、样式、公共控件、日志"]
    Common["BarChip.Common<br/>公共模型、枚举、工具"]
    WinApi["WinApi<br/>Win32Api简易调用"]
    LiteDB[("data.db<br/>用户与权限数据")]
    LocalStorage[("%LocalAppData%/Pss/Storage<br/>参数配置数据")]

    App --> View
    App --> Permission
    App --> Language
    App --> Share

    View --> Permission
    View --> Flow
    View --> Tcp
    View --> File
    View --> Language
    View --> Share
    View --> Common

    Flow --> Action
    Action --> Tcp
    Action --> Spectrometer
    Action -->Instrument
    Action --> File

    Permission --> LiteDB
    File --> LocalStorage
    Share --> WinApi
    File --> WinApi
```

## 2. 主要功能模块

| 模块 | 功能 |
| --- | --- |
| `BarChip.App` | 应用启动、依赖注入、日志初始化、模块加载、登录入口 |
| `BarChip.View` | 主窗口、菜单导航、参数设置、操作、校准、硬件配置、用户管理界面 |
| `BarChip.PermissionControl` | 用户登录、角色管理、模块权限、权限规则，使用 LiteDB 保存 |
| `FlowEngine` | 按“流程 → 工位 → Action”顺序执行测试流程，支持暂停、继续、停止、失败处理和日志 |
| `TcpCommunication` | 通过 TCP 与运动控制器、设备控制器或其他外部服务进行请求/响应通讯 |
| `Spectrometer` | 光谱仪统一接入接口，支持 LAN、GPIB、VXI 等连接方式 |
| `FileOperation` | 使用 `LocalStorage` 保存参数，使用 INI 保存传统配置，使用 CSV 导出测试结果 |
| `BarChip.Language` | 多语言资源和语言切换 |
| `BarChip.Share` | 公共主题、样式、控件、日志和界面资源 |
| `BarChip.Common` | 公共数据模型、枚举、属性和工具类 |
| `WinApi` | Windows 底层 API 封装 |

## 3. 程序运行流程

```mermaid
flowchart TD
    A["程序启动"] --> B["加载语言、主题、日志"]
    B --> C["初始化权限数据库和权限服务"]
    C --> D["显示登录窗口"]
    D --> E{"登录成功?"}
    E -- 否 --> F["退出程序"]
    E -- 是 --> G["进入主窗口"]
    G --> H["加载主菜单"]
    H --> I["按需加载对应功能模块"]
    I --> J{"用户选择功能"}

    J --> K["操作页面"]
    J --> L["参数设置页面"]
    J --> M["系统设置页面"]
    J --> N["校准页面"]
    J --> O["用户管理/权限管理"]

    L --> P["读取测试参数"]
    P --> Q["LocalStorage 本地 JSON"]
    Q --> R["编辑测试条件"]
    R --> S["保存参数"]

    K --> T["创建业务流程"]
    T --> U["ProcessDefinition<br/>任务线"]
    U --> V["ProcessRunner 执行"]
    V --> W["Action 按顺序执行"]
    W --> X["TCP 运动控制/设备通讯"]
    W --> A1["仪表加电"]
    W --> Y["光谱仪采集数据"]
    X --> Z["测试结果"]
    Y --> Z
    A1 --> Z
    Z --> AA["保存或导出结果"]
    AA --> AB["LocalStorage / CSV / 日志"]
```

## 4. 业务功能接入流程

新增一个设备测试或生产动作时，主要按照以下路径接入：

```text
业务页面
  ↓
创建 ProcessDefinition
  ↓
添加 StationDefinition
  ↓
添加具体业务 Action
  ↓
Action 调用 TcpCommunication 或 Spectrometer
  ↓
结果写入流程业务数据
  ↓
保存到 LocalStorage 或导出 CSV
```

其中：

- `FlowEngine` 负责流程、工位和 Action 的执行顺序以及运行状态控制。
- 业务 Action 负责具体动作，例如运动控制、设备通讯、采集数据和结果计算。
- `TcpCommunication` 负责与 TCP 设备或运动控制器交互。
- `Spectrometer` 负责统一光谱仪接入。
- `FileOperation` 负责参数持久化、INI 配置和 CSV 结果导出。
- `BarChip.View` 负责页面展示、参数编辑和流程启动入口。

## 5. 当前项目状态说明

`FlowEngine`、`TcpCommunication`、`Spectrometer` 当前是独立能力模块，完整的设备测试闭环需要由业务层继续实现具体的 Action 并接入操作页面。

当前工作区中 `BarChip.Core`、`BarChip.File` 已处于删除状态，但解决方案和部分项目引用仍保留，属于旧模块引用，后续需要清理或恢复。
