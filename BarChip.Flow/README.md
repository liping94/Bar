# 工位流程配置

入口：**参数设置 → 选中工位 → 流程配置**。先从左侧拖入 Action，再把开始节点右侧端口连接到 Action 左侧端口，依次连接到结束节点。连线决定执行顺序，与坐标、保存文件中的数组顺序无关。

- 点击左侧 Action 查看用法；从库拖入创建节点，在画布内拖动只移动已有节点。
- 节点选中后显示端口及四角尺寸手柄；输入为左侧空心圆，输出为右侧实心三角。拖动四角调整大小，尺寸随工位配置保存。连接过程中会临时显示其它节点的端口。
- 滚轮以鼠标位置为中心缩放，右键拖动画布平移；画布底部悬浮工具栏可复位或适应全部节点。工具栏始终居中，属性抽屉只覆盖其上方的画布，不改变工具栏的位置或尺寸。
- 属性栏以浮层抽屉从右向左滑出，开关时画布尺寸、缩放与视角保持不变。右上角“×”或 Escape 可收起；点击节点或底部“属性”按钮重新展开。点击空白处取消选择并收起属性。
- 选中连线会高亮并显示两端热点，起点为输出三角，终点为输入圆圈；拖动到其它节点／对应端口即可改接。禁止自连、分支与环；无效落点、空白处松手或 Escape 取消时保留原连接。切换工位也会取消尚未完成的改接。
- 选中节点或连线后按 Delete，或点击“删除选中”。开始和结束节点不能删除。
- “校验流程”检查完整路径、参数与 C# 编译错误，点击问题可以定位节点。
- 可以保存未完成的草稿，但草稿不能转换为可执行流程。
- 所有工位的流程随原有“保存”按钮写入 Param；仅打开页面不会自动写文件。

## 新增 Action

`FlowEngine` 保留原有执行接口，仅增加元数据特性。具体 Action 推荐放在业务类库，既可以直接实现 `IFlowAction`，也可以继承 `FlowAction<TData>`。

```csharp
using FlowEngine;

[FlowAction("my-product.acquire", "采集数据",
    Display = "使用当前工位的设备采集数据，结果写入业务上下文。",
    Icon = "Action", SupportsScript = true)]
public sealed class AcquireAction : FlowAction<MyData>
{
    private readonly IMyDevice _device;
    public AcquireAction(IMyDevice device) => _device = device;

    [FlowParameter("采样次数", Description = "1 至 100 次。",
        DefaultValue = 3, Minimum = 1, Maximum = 100, Order = 0)]
    public int Samples { get; set; } = 3;

    protected override async Task ExecuteAsync(
        ProcessContext<MyData> context, CancellationToken cancellationToken)
    {
        context.Data.Result = await _device.ReadAsync(Samples, cancellationToken);
    }
}
```

在 `ConditionNavigationModule.RegisterTypes` 的 `FlowEditorServices.Register` 参数中追加业务 Action 所在程序集，例如 `typeof(AcquireAction).Assembly`；构造函数需要的设备服务照常注册到 Prism 容器。Action 本身自动按瞬态类型注册，无需逐个维护列表。扫描不会创建实例或调用设备。未标记、抽象、开放泛型及非 Action 类型不展示。

`FlowActionAttribute.Id` 是保存文件中的稳定标识，发布后不要修改。`Name` 是默认显示名，`Display` 是用法说明。内置图标键为 `Clock`、`Log`，其它键使用通用 Action 图标；扩展图标映射位于 `FlowActionLibraryItem.IconGlyph`。重复 ID 会报告冲突并禁止构建流程，找不到的 Action 会保留原配置等待修复。

只暴露带 `FlowParameterAttribute` 的公开可读写属性。支持字符串、布尔、枚举、整数和浮点数及可空值。显示默认值以特性的 `DefaultValue` 为准，请与属性初始化值保持一致；扫描不会读取实例属性。参数按属性名保存，修改已发布的属性名需要自行迁移配置。数值文本按不变区域格式保存，小数点使用 `.`。

## C# 脚本

支持脚本的节点可以选择 **内置逻辑** 或 **C# 脚本**，默认内置逻辑。选择脚本后不创建、不执行原 Action。切换执行方式保留参数和脚本文本。

```csharp
await Context.WaitIfPausedAsync(CancellationToken);
await Task.Delay(100, CancellationToken);
Context.Log((string)Parameters["Message"]!);
// Context.GetData<MyData>() 读取本次物料的业务数据。
// Context.GetStationSettings<MySettings>() 读取本次工位的配置。
```

- `Context`：`IProcessContext`，提供业务数据、工位/公共配置、日志和暂停协作。
- `Parameters`：按参数元数据转换后的只读字典，例如整数属性是 `int`，枚举属性是该枚举类型。
- `CancellationToken`：当前流程的终止令牌，异步等待和长循环应主动响应。

脚本编辑使用 `FlowScriptEditorView`（UserControl），通过 HandyControl `Dialog.Show(..., "HomePage")` 显示在应用内部，标题栏、背景及编辑器跟随应用主题。可拖动右下角调整大小，或点击标题栏按钮最大化／还原编辑区域。

脚本可引用注册的 Action 程序集中的公开类型，使用完整类型名或 `using`。`检查` 仅编译，不执行；返回错误行列并在编辑器标记。`应用` 将当前文本写回指定工位节点（允许保存语法未完成的草稿），`取消`/关闭弹层不会写回。随后仍需点击工位页面的“保存”。

Monaco 提供 C# 高亮、折叠、查找替换、上下文提示及 Roslyn 错误位置，不包含完整 C# 语言服务器。脚本在宿主进程内执行，适用于可信的本机流程配置，不是隔离沙箱；停止采用协作取消，不能强制终止不响应令牌的死循环。

## 转换为现有引擎流程

`BarChip.Flow` 不依赖 WPF 或 Prism，`FlowDefinitionBuilder.BuildStation` 接收图配置和 Action 工厂，输出原有 `StationDefinition`。WPF 提供的 `FlowEditorServices.BuildStation` 还会复制整份工位参数（包括派生计量参数），避免运行中的工位设置与编辑器共用实例。

```csharp
// 在 UI 线程上捕获配置。每次物料执行重新构建，工厂使用瞬态 Action 注册。
var services = container.Resolve<FlowEditorServices>();
var definition = new ProcessDefinition("产品流程");
foreach (var station in appContext.Condition!.StationConditions)
{
    definition.Add(services.BuildStation(station,
        type => (IFlowAction)container.Resolve(type)));
}

// 公共配置和 MyData 也应由调用方按本次运行创建/快照。
var runner = new ProcessRunner<MyData>(definition);
var result = await runner.RunAsync(new MyData(), cancellationToken);
```

以上适配会在执行前校验，失败抛出 `FlowConfigurationException`，其 `Issues` 包含节点 ID。开始、结束节点和坐标不进入执行列表。原有 `.Add(action)` 编写方式、暂停、停止、日志和失败处理仍可直接使用。本次不增加生产运行按钮，不触发真实设备操作。

## 编辑器依赖与离线发布

- Nodify 7.3.0：WPF 原生节点编辑。
- WebView2 SDK 1.0.4258.31：脚本窗口，目标机器需安装 Microsoft Edge WebView2 Runtime。
- Monaco 0.57.0：资源已经打包在 `BarChip.View/FlowEditorWeb/dist`，构建及发布自动复制，不从 CDN 加载。
- Roslyn C# Scripting 4.11.0：.NET 侧编译与执行。

普通 .NET 编译不需要 Node.js。修改前端资源后，在 `BarChip.View/FlowEditorWeb` 执行：

```text
pnpm install --frozen-lockfile
pnpm build
```

提交源文件、锁文件及更新后的 `dist`。`dist` 内保留 Monaco 许可证和打包器生成的许可声明。脚本窗口使用本地虚拟站点和 JSON 消息桥传递文本，不把用户 C# 拼接成 JavaScript。

## 验证

```text
dotnet run --project BarChip.Flow.Tests
dotnet run --project FlowEngine.Tests
dotnet run --project BarChip.View.Tests -- --filter Flow
dotnet run --project BarChip.View.Tests
```

UI 测试使用隐藏 WPF 宿主、临时参数文件和独立 WebView 配置。可设置 `BAR_FLOW_PREVIEW_DIR` 输出实际画布及脚本编辑器截图。测试不连接设备、不读写正式 Param 文件。

本次结果及原有失败项见 [验证记录](VERIFICATION.md)。
