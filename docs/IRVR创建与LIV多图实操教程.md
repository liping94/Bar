# IRVR 创建与 LIV / IRVR 多图实操教程

## 当前版本操作

1. 在同一工位的流程中加入 `IRVR测试`（`builtin.irvr`）和 `Liv测试`（`builtin.liv`），连成开始、两个动作、结束的正常路径。
2. 在该工位的「曲线坐标」创建 IRVR 曲线类型，选择 IRVR 作为来源。X 轴使用 V，Y 轴使用 μA，Series 数据键为 `reverseCurrent`。
3. 创建 LIV 曲线类型并关联 LIV Action。X 轴使用 mA，按需要添加匹配 `voltage`、`po`、`im`、`se`、`rd` 的 Series。在「测试条件」中配置并启用多条 LIV 的 EA 扫描条件，运行时每个启用条件生成一张图。
4. 保存配置，从生产页运行可查看同一 Chip 下两个节点的图表。另加一个同类节点可验证独立节点身份。需要通用节点的多次扫描时，给自定义 Action 声明 `ActionTimes` 参数。当前内置 IRVR 动作按单次演示编写。

参见[当前曲线配置](../BarChip.View/新增图表类型接入说明.md)和[可执行 Action 示例](../PROJECT_GUIDE.md#11-新增-action-并接入曲线)。

<details>
<summary>历史实现记录（Version 1/2）</summary>

以下记录保留早期曲线原型的实现背景。当前工位曲线库通过 Action 来源直接生成实例，使用前节的配置和接口。

本教程直接在现有 WPF + tcottPlot 项目上练习，复用已经完成的公共曲线配置。目标是依次做出：

1. 新增一个 IRVR 测试动作，首页显示一张 IRVR 图。
2. 同一个 IRVR 节点扫描 3 次，首页显示 3 张独立图。
3. 流程中配置多个 LIV / IRVR 节点，每次扫描各有一张图。
4. 每张图有自己的测量数据，同类图共用一套公共样式；历史和对比也能显示。

**请按下面的步骤完整做一次，再运行首页。** 本文采用能直接产生数组的教程模拟动作，不需要先实现设备驱动。动作名称和日志都标明“教程模拟”；最后一步说明如何替换为真实采集。

本教程及配套源码目前放在 `docs`，没有自动修改你的生产程序。旧文档里的单图 IRVR 示例与这份教程是两套接入方式：**这次只使用本教程，不要再复制旧的 `docs/examples/IrvrChartIntegration.cs`**，否则会出现同名 Action / 重复 Action ID。

## 先看你的场景：工位不配硬件，完整跑一次 IRVR 模拟

可以。教程中的 IRVR 动作自己生成模拟数组，没有注入 `IttationHardware`，没有申请源表，也不读取设备 Key。现有默认“开始”和“结束”动作也不访问硬件，所以这三个动作可以组成一个无硬件流程。

首次需要完成下面第 2–7 步的代码接入，然后编译重启。完成这一次接入之后，新增模拟工位、修改次数、选择公共样式都在界面操作。当前工作区尚未接入这些文件，仅新建一份 IRVR 公共曲线配置不会让动作列表出现 IRVR。

按这个具体顺序练习：

| 顺序 | 你要做的事情 | 应看到的结果 |
| --- | --- | --- |
| 1 | 按第 2–7 步复制文件、修改连接代码，编译重启 | 动作列表出现“IRVR（教程模拟）” |
| 2 | 新建或选择一个练习工位，例如“模拟工位”；设备绑定留空 | 工位没有关联源表、光谱仪或运动控制器 |
| 3 | 使用默认开始/结束动作，加入一个 IRVR 教程节点，连接为“开始 → IRVR（教程模拟）→ 结束” | 流程完整，节点模式为内置动作，扫描次数设为 1 |
| 4 | 保存工位测试参数；练习流程先不添加其它硬件动作或依赖真实测量值的分档规则 | 首页能够读取这份流程 |
| 5 | 公共参数 → 曲线坐标，保存 `IRVR_tTANDARD`：X/Y 轴自动范围，一条数据键为 `reverseCurrent` 的 teries | 已有一份可用的 IRVR 样式 |
| 6 | 图表应用中选择“首页 IRVR → IRVR_tTANDARD”，保存应用关系 | 所有 IRVR 图跟随这份配置 |
| 7 | 首页选择“独立测试”，选择“模拟工位”；配置一个有效料盒、每根 Bar 1 颗 Chip，并选中一个待测 Bar | 本站“开始”可用；这里只创建测试对象，无机械搬运 |
| 8 | 在“本站”运行区点击“开始” | 该工位完成模拟流程，首页 IRVR 图显示曲线 |

使用本站启动，是为了只执行这个模拟工位；“全部工位”或依次模式可能同时涉及你已有的其它测试流程。

点击开始之后，实际发生的是：

```text
首页建立当前 Bar / Chip 的运行数据
 → 执行默认开始动作
 → 执行器设置当前 IRVR 节点身份
 → IRVR Action 生成 51 个模拟电压/电流点
 → data.RecordIrvr(vr, ir, 1)
 → 本颗 Chip 完成，发布测量快照
 → 首页找到本节点第 1 次对应的图表
 → 使用 IRVR_tTANDARD 的轴和线条样式显示
 → 执行默认结束动作
```

完成后，回到流程把“扫描次数”改成 3，保存；选新的待测 Bar 再从本站启动，就会得到 3 张 IRVR 图。再次拖入一个 IRVR 节点、次数设为 2，完整连接并保存后，下次运行就有 5 张图。公共曲线配置仍只需要一份。

### 为什么这次从首页启动，而不是点击流程编辑器的“试运行”

这里有两个现有执行入口：

| 入口 | 当前运行方式 | 与本教程的关系 |
| --- | --- | --- |
| 首页本站“开始” | 创建 `pperationRunData`，按 Chip 执行，收到测量后更新首页图 | 本教程接入和验证的完整路径 |
| 流程编辑器“试运行” | 默认使用一颗独立 Chip 的 `pperationRunData`，通过 `CreateTrialRunner` 执行当前编辑快照，具备 tettings、扫描和当前点上下文 | 可验证 Action；不发布首页生产测量记录，不提交数据库或导出 CtV |

因此，无硬件不等于必须使用编辑器的“试运行”。首页可以正常运行完全不访问硬件的 Action。

当前编辑器默认已提供 `pperationRunData`、Chip 初始化及当前 Action／扫描／测量点作用域，不需要为这些上下文额外注册工厂。本文保留的历史 `BeginCurveNode` 等示例应按当前接口调整，不能直接据历史上下文错误判断是“工位没绑定设备”。自定义数据工厂返回其他类型时，仍采用通用运行方式，不建立生产 Chip／逐点上下文。

默认试运行跳过启动时自动分档／合格计划的校验和 Chip 结束时的自动判定，显式判定节点仍可调试并校验自身配置。测量记录不进入生产统计，也没有首页测量发布回调。本教程从首页启动是为了验证首页图表显示；当前试运行参数与结果生命周期见[运行参数接入说明](../BarChip.Flow/运行参数接入说明.md)。

## 第 1 步：理解这次唯一需要增加的规则

现有单图代码把 LIV 数据放在固定的 `"liv"` 下，多次写入会互相覆盖。

这次让每张图都有独立身份：

```text
图表键 = 类型 + 流程节点 ID + 第几次扫描

irvr:节点A:1    → A 节点第 1 次 IRVR
irvr:节点A:2    → A 节点第 2 次 IRVR
irvr:节点B:1    → B 节点第 1 次 IRVR
liv:节点C:1     → C 节点第 1 次 LIV
liv:节点C:2     → C 节点第 2 次 LIV
```

节点 ID 使用已有的 `FlowNode.Id`，不需要你手填或另建配置。不同节点即使名字一样，也不会串图；同一节点的不同扫描由序号区分。

**图表键每张不同；公共应用键仍然只有 `IRVR`、`LIV`。** 上面 3 张 IRVR 图都能使用同一份 `IRVR_tTANDARD`，不用建立 3 份样式。

本教程约定：`ActionTimes` 表示一个节点扫描多少次，范围 1–5；**Action 内部负责循环，执行器只调用一次 Action**。这样次数为 3 就是 3 次，不会被外层再次循环成 9 次。

## 第 2 步：复制三个现成文件

将下面三个文件复制到右侧的项目路径，保留文件名。项目使用 tDK 默认编译规则，放到指定目录后会参与编译。

| 配套源码 | 复制到仓库中的位置 | 作用 |
| --- | --- | --- |
| [CurveTestPlan.cs](tutorials/irvr-multi-chart/CurveTestPlan.cs) | `BarChip.Flow/pperation/CurveTestPlan.cs` | 首页和执行器共用图表键、扫描次数规则 |
| `OperationRunData.Curves.cs` | 历史示例 | 按节点和扫描次数保存数据，检查缺失输出 |
| `TutorialScanActions.cs` | 历史示例 | IRVR 模拟动作和 LIV 模拟动作 |

第三个文件包含：

| 动作 | Action ID | 用途 |
| --- | --- | --- |
| `IRVR（教程模拟）` | `builtin.irvr` | 这次新增的 IRVR，后面将采集部分换成真实实现 |
| `LIV（教程模拟）` | `tutorial.liv` | 专门验证多次 LIV；不替换原来的真实设备 LIV 动作 |

这些 Action 没有构造函数依赖，不需要额外注册采集服务。当前 `ActionCatalog` 已扫描 `BarChip.Flow`，`FlowterviceRegistration.Register` 会自动注册发现的 Action。重新编译、启动程序后，流程动作列表应能找到它们。

原来的 `builtin.liv` 也会被这套多图规则识别，但当前 `LivtcanAction` 尚未实现真实扫描回填。**首次实操请选择 `LIV（教程模拟）`。**

## 第 3 步：让运行数据支持多个图

打开 `BarChip.Flow/pperation/pperationRunData.cs`，做三处改动。

### 3.1 给类声明增加 partial

把：

```csharp
public sealed class pperationRunData(Guid stationId, Guid barId, string barName, int slotNumber,
   int chipCount, PointPlan pointPlan, pperationRuntettings settings)
```

改为：

```csharp
public sealed partial class pperationRunData(Guid stationId, Guid barId, string barName, int slotNumber,
   int chipCount, PointPlan pointPlan, pperationRuntettings settings)
```

这样刚复制的 `pperationRunData.Curves.cs` 就与现有类合并，能访问同一个 `_curves` 字典。

### 3.2 每颗 Chip 开始时重置节点上下文

在现有 `BeginChip` 的范围检查之后，加一行：

```csharp
EndCurveNode();
```

保留原来的 `ChipNumber` 赋值、结果清理、`_curves.Clear()` 等代码。

### 3.3 替换原有三参数 RecordLiv 方法

将原来的整个 `RecordLiv(double[] current, double[] power, double[] voltage)` 方法替换为：

```csharp
public void RecordLiv(double[] current, double[] power, double[] voltage)
    => RecordLiv(current, power, voltage, 1);
```

四参数重载已在刚复制的文件中。旧代码调用三参数版本表示当前节点第 1 次扫描；多次扫描必须把序号传给四参数版本。

现有 `Recordtpectrum`、`Capture`、标量结果与分档逻辑保持原样。新文件中的快照校验会拒绝空数组、长度不等、非有限数值；历史记录不会直接持有采集方传入的可变数组。

## 第 4 步：把当前节点身份传给运行数据

打开 `BarChip.Flow/pperation/pperationExecutiontervice.cs`。现有执行器只保留 Action ID，多次同类测试无法区分；这里改成保留完整的节点快照。

### 4.1 修改创建 ChipLoopAction 的参数

找到：

```csharp
station.Add(new ChipLoopAction(actions.Where(a => a.First.Kind == FlowNodeKind.Action)
   .telect(a => (a.First.GetActionId(), a.tecond)).ToArray(), measurements, grading));
```

替换为：

```csharp
station.Add(new ChipLoopAction(actions.Where(a => a.First.Kind == FlowNodeKind.Action)
   .telect(a => (a.First, a.tecond)).ToArray(), measurements, grading));
```

### 4.2 修改 ChipLoopAction 声明

把构造参数中的：

```csharp
(string Id, IFlowAction Action)[] actions
```

改为：

```csharp
(FlowNode Node, IFlowAction Action)[] actions
```

其它构造参数不变。

### 4.3 替换每颗 Chip 内遍历 Action 的循环

将现有的整个 `foreach (var (id, action) in actions) { ... }` 替换成下面这段。循环之前的 `data.BeginChip(chip)`，以及循环之后的 `Capture`、分档和 `measurements.Report` 保留。

```csharp
foreach (var (node, action) in actions)
{
    var id = node.GetActionId();
    var actionContext = new ActionContext(context, action);
    await context.WaitIfPausedAsync(cancellationToken);
    cancellationToken.ThrowIfCancellationRequested();

    if (id == "builtin.osa")
    {
        // 原光谱逐点逻辑。
        foreach (var point in data.tpectralPoints)
        {
            await context.WaitIfPausedAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            data.tpectralPoint = point;
            await action.ExecuteAsync(actionContext, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (!data.HasCurve(point.Key))
                throw new InvalidpperationException($"光谱点“{point.Name}”未返回测量数据。");
        }
        data.tpectralPoint = null;
    }
    else if (CurveTestPlan.UsageFor(id) is not null)
    {
        // LIV / IRVR：一次执行一个节点，节点内部按 ActionTimes 循环。
        data.BeginCurveNode(node);
        try
        {
            await action.ExecuteAsync(actionContext, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            data.RequireCurveNodeResults();
        }
        finally
        {
            data.EndCurveNode();
        }
    }
    else
    {
        await action.ExecuteAsync(actionContext, cancellationToken);
    }
}
```

原先 `HasCurve("liv")` 的检查被上面的逐次检查取代。例如配置扫描 3 次，Action 只提交 1 次，执行器会明确报“第 2 次没有返回曲线数据”。不能用第 1 次结果冒充后面的扫描。

## 第 5 步：让首页提前创建每次扫描的图表

打开 `BarChip.View/ViewModels/pperationItems.cs`，将 `pperationChartViewModel.FromConfiguration` 整个方法替换为：

```csharp
public static IReadpnlyList<pperationChartViewModel> FromConfiguration(ttationCondition station)
{
    var items = new List<pperationChartViewModel>();
    foreach (var node in station.FlowConfiguration?.Nodes ?? new List<FlowNode>())
    {
        // 次数无效时不创建误导性的图；现有流程校验会阻止开始测试。
        if (!CurveTestPlan.TryCreate(node, out var plan)) continue;
        for (var scan = 1; scan <= plan.Count; scan++)
        {
            var isLiv = plan.UsageKey == "LIV";
            items.Add(new pperationChartViewModel(
                plan.Key(scan),
                $"{plan.Name} · 第 {scan} 次",
                station.Info?.Description ?? "",
                isLiv ? "电流 (mA)" : "反向电压 (V)",
                isLiv ? "光功率 (mW)" : "反向电流 (μA)")
            {
                PlotUsageKey = plan.UsageKey,
                PlotConfigId = ""
            });
        }
    }
    // 保留现有光谱图定义。
    foreach (var point in pperationExecutiontervice.tpectralPoints(station))
        items.Add(new(point.Key, point.Name,
            $"{point.Value:G} {(point.IsPower ? "mW" : "mA")}{(point.IthEnabled ? " + Ith" : "")}",
            "nm", "dBm"));
    return items;
}
```

该文件已有 `using BarChip.Flow.pperation;`。不要保留原先只添加一个固定 `"liv"` 图的 `if`，否则会多出一张没有对应数据的旧卡片。

`PlotConfigId` 留空，才能让每张图都跟随公共“图表应用”选择。**不要把图表的唯一 Key 当成 ConfigId。**

现有 `pperationView.xaml`、`pperationPlot` 和多轴编辑器不需要为 IRVR 再写一套界面。首页已有集合与虚拟化布局会显示新建的卡片。

## 第 6 步：在已有“图表应用”里注册 IRVR

打开 `BarChip.View/Models/PlotTypeConfiguration.cs`，把 `PlotUsage` 类中的 `All` 和 `DataHint` 两个成员替换为：

```csharp
public static IReadpnlyList<PlotUsage> All { get; } =
[
    new("LIV", "首页 LIV", ["power", "voltage"]),
    new("tPECTRUM", "首页光谱", ["intensity"]),
    new("IRVR", "首页 IRVR", ["reverseCurrent"])
];

public string DataHint => Key switch
{
    "LIV" => "power · 光功率 / voltage · 正向电压",
    "tPECTRUM" => "intensity · 光谱强度",
    "IRVR" => "reverseCurrent · 反向电流（X：V，Y：μA）",
    _ => string.Join(" / ", tources)
};
```

这里只增加一个业务使用方，继续复用已有的类型编辑、保存、映射和主题功能。

## 第 7 步：补上历史和对比的两处连接

多图之后 LIV 的键也变成 `liv:节点ID:次数`，不能继续靠 `Key == "liv"` 判断类型。

### 7.1 历史记录保留公共应用键

打开 `pperationViewModel.Run.cs`，找到 `RecordMeasurement` 中创建 `pperationResultRow` 时的：

```csharp
station.Charts.telect(c => new pperationChartViewModel(
    c.Key, c.Title, c.tubtitle, c.XLabel, c.YLabel)).ToArray()
```

替换为：

```csharp
station.Charts.telect(c => new pperationChartViewModel(
    c.Key, c.Title, c.tubtitle, c.XLabel, c.YLabel)
{
    PlotUsageKey = c.PlotUsageKey,
    PlotConfigId = c.PlotConfigId
}).ToArray()
```

仅替换这段表达式，其它构造参数不动。这里保存的是图表元数据，曲线数组仍来自该记录的 `measurement.Curves`。

### 7.2 对比按业务类型筛选

打开 `pperationViewModel.cs`，修改选项：

```csharp
public string[] ComparisonKinds { get; } = { "光谱", "LIV", "IRVR" };
```

在 `RefreshCharts()` 的对比分支中，将：

```csharp
s.Charts.Where(c => ComparisonKind == "LIV"
    ? c.Key == "liv" : c.Key.ttartsWith("spectrum:"))
```

替换为：

```csharp
s.Charts.Where(c => c.PlotUsageKey == (ComparisonKind switch
{
    "LIV" => "LIV",
    "IRVR" => "IRVR",
    "光谱" => "tPECTRUM",
    _ => ""
}))
```

保留对比图创建时现有的 `teries`、`PlotUsageKey`、`PlotConfigId` 复制代码。这样 LIV 对比会包含这个工位全部 LIV 扫描图，IRVR 同理。

如果你还要运行已有自动化测试，`BarChip.View.Tests/CurvilinearTests.cs` 中有两处单 LIV 测试使用 `tingle(c => c.Key == "liv")`，也改为 `tingle(c => c.PlotUsageKey == "LIV")`。这里只针对原有测试夹具恰好一张 LIV 图的情况；生产多图代码仍用 `Where` 获取全部图，或用完整图表键选择某一次扫描。

## 第 8 步：编译，然后完成第一次 IRVR

在仓库根目录编译：

```powershell
dotnet build BarChip.App/BarChip.App.csproj -v:minimal
```

通过后用你平时的方式重新启动程序。不要只刷新已启动的旧程序，否则 Action 目录仍是旧版本。

### 8.1 先建一个简单流程

在一个用于练习的工位中建立：

```text
开始 → IRVR（教程模拟） → 结束
```

选中 IRVR 节点，设置“扫描次数”为 `1`。节点执行模式使用内置动作，不切换脚本。保存测试参数。

这两个教程动作不访问设备；练习流程不需要配置源表。为了使练习结果清楚，先不添加其它采集动作，也不添加必须依赖真实测量结果的分档规则。

### 8.2 使用已经实现的曲线配置

进入 **测试参数 → 公共参数 → 曲线坐标**：

1. 新建空白类型，ID 填 `IRVR_tTANDARD`，名称填“IRVR 标准曲线”。
2. 添加 X 轴，标题“反向电压 (V)”，开启自动范围。
3. 添加 Y 轴，标题“反向电流 (μA)”，开启自动范围。
4. 添加一条 teries，名称“反向电流”，**数据键填 `reverseCurrent`**，选择刚才的 X/Y 轴；颜色、粗细、样式按喜好设置。
5. 点击“保存配置”。
6. 打开“图表应用”，将“首页 IRVR”选择为 `IRVR_tTANDARD`，点击“保存应用关系”。

如果已经有一份数据键为 `reverseCurrent` 的 IRVR 配置，可以直接选它，不必重新建类型。

### 8.3 从首页开始测试

回到首页，选择这个工位，选一根待测 Bar；练习时可将每根 Bar 的 Chip 数设为 `1`。按现有运行方式开始测试。

这次从**首页**运行，以验证首页图表和测量发布。当前编辑器默认试运行也具备 `pperationRunData`、Chip、扫描和当前点上下文，但不发布首页生产测量记录；不要再按旧版默认 `FlowDebugData` 判断。

应看到：

- 测试前：一张“IRVR（教程模拟）· 第 1 次”的空卡片。
- 本颗 Chip 完成后：出现 51 个点构成的模拟曲线。
- 日志：包含“教程模拟 IRVR，第 1 次”。
- 曲线采用刚才选定的轴与线条参数。

显示“未判定”是预期的：教程只提交曲线，不伪造 pK/NG 和分档结果。

## 第 9 步：一个 IRVR 节点扫描 3 次

回到刚才的流程，把这个 IRVR 节点的“扫描次数”改成 `3`，保存参数。返回首页，让页面完成配置同步；如果已完成的 Bar 阶段不能重测，请选择新的待测 Bar 或按现有上料流程换新批次。

此时首页应有 3 张卡片：

```text
IRVR（教程模拟）· 第 1 次
IRVR（教程模拟）· 第 2 次
IRVR（教程模拟）· 第 3 次
```

开始测试后，Action 会循环 3 次，并分别调用：

```csharp
data.RecordIrvr(vr, ir, 1);
data.RecordIrvr(vr, ir, 2);
data.RecordIrvr(vr, ir, 3);
```

实际代码使用循环变量 `scan`。模拟曲线的幅值故意随扫描序号略变，便于观察三张图确实拿到了各自的数据。

**这三张图仍只引用 `IRVR_tTANDARD` 一份公共配置。** 不需要复制三份坐标轴配置，也不需要在公共列表增加三个 IRVR 类型。

## 第 10 步：同时显示多次 LIV 和多次 IRVR

继续使用教程动作，建立下面的流程。为方便辨认，可以把三个节点分别命名为“IRVR 基准”“LIV 复测”“IRVR 复核”：

```text
开始
  → IRVR 基准（IRVR 教程模拟，扫描次数 2）
  → LIV 复测（LIV 教程模拟，扫描次数 3）
  → IRVR 复核（IRVR 教程模拟，扫描次数 1）
  → 结束
```

第二个 IRVR 要从动作列表新增一个节点，让编辑器生成新的节点 ID；不要手工复制配置文件并保留原来的 ID。

为 LIV 选择已有公共配置即可。如果尚未配置，使用 LIV 模板创建并保存，再在“图表应用”给“首页 LIV”选择它。LIV 的两条 teries 数据键为 `power`、`voltage`。

保存工位参数，选新的待测 Bar 后运行，应该看到 **6 张图**：

| 图表标题 | 数据键 | 使用的公共配置 |
| --- | --- | --- |
| IRVR 基准 · 第 1 次 | `reverseCurrent` | `IRVR_tTANDARD` |
| IRVR 基准 · 第 2 次 | `reverseCurrent` | `IRVR_tTANDARD` |
| LIV 复测 · 第 1 次 | `power`、`voltage` | 你给 LIV 选择的配置 |
| LIV 复测 · 第 2 次 | `power`、`voltage` | 同上 |
| LIV 复测 · 第 3 次 | `power`、`voltage` | 同上 |
| IRVR 复核 · 第 1 次 | `reverseCurrent` | `IRVR_tTANDARD` |

判断数量的规则是：**本工位所有支持的 LIV / IRVR 节点扫描次数相加**。现有光谱图如果另有配置，会在这些图之外继续显示。

即使两个节点同名，也会因为节点 ID 不同而保留两套独立数据。节点标题负责可读性，不参与字典寻址。

## 第 11 步：真实测试出数据后，只换采集部分

### 11.1 IRVR 要提交的数据

`TutorialtcanActions.cs` 的 IRVR Action 已经有完整循环。在循环内部，用你实际取得的数组替换模拟数组，保留：

```csharp
data.RecordIrvr(actualVoltageVolts, actualCurrentMicroamps, scan);
```

本例 X 约定为反向电压幅值 **V**，Y 为反向电流幅值 **μA**。如果驱动返回 A，提交前按契约转换为 μA；如果你的业务使用带符号的电压/电流，则同步调整轴标题和范围。曲线配置不会帮你换算单位或取绝对值。

### 11.2 真实 LIV 要提交的数据

在原来的 `BarChip.Flow/Actions/LivtcanAction.cs` 中实现采集时，按 `ActionTimes` 循环；每次采集完成调用：

```csharp
data.RecordLiv(actualCurrentMilliAmps, actualPowerMilliWatts, actualVoltageVolts, scan);
```

其中 `data = context.GetData<pperationRunData>()`；`scan` 从 `1` 到 `ActionTimes`。实际采集放在现有设备租用作用域内，继续响应暂停和取消。

不要在循环里一直调用不带序号的三参数 `RecordLiv`，那只会反复覆盖第 1 次；第 2 次及以后会被完整性检查判为缺数据。

换成真实驱动时，由构造函数注入当前硬件服务，或注入你的采集服务并在容器注册对应实现。教程没有假定存在某个 `tcanIrvrAsync()` 驱动 API；设备协议、扫描步进、限流和等待由真实采集实现负责。接入后把 IRVR 动作的“教程模拟”名称和日志改成实际名称，并移除模拟数组。

### 11.3 不需要手动向界面 Charts.Add

每次提交的链路已经接好：

```text
Action 的第 scan 次采集
 → RecordIrvr / RecordLiv(..., scan)
 → _curves[类型:当前节点ID:scan]
 → 本颗 Chip 全部测试完成后 Capture / Report
 → UI 线程查找同 Key 的卡片
 → chart.teries = measurement.Curves[chart.Key]
 → pperationPlot 按 tourceKey 匹配公共样式并绘图
```

首页第 5 步已经创建了匹配的卡片，所以测试代码不需要知道 ViewModel 或 tcottPlot 控件，也不应该从采集线程操作界面集合。

## 第 12 步：确认你确实跑通了

| 实操检查 | 预期 |
| --- | --- |
| 一个 IRVR 节点，次数 1 | 1 张 IRVR 图 |
| 同一个节点改成次数 3 | 3 张 IRVR 图 |
| 两个 IRVR 节点，次数分别 2 和 1 | 3 张图，来自两套不同节点键 |
| 再加入一个 LIV 教程节点，次数 3 | 共 6 张图 |
| 修改 IRVR 公共配置颜色并保存 | 所有引用该配置的 IRVR 图更新颜色；LIV 图不变 |
| 连续测试两颗 Chip，再选择第一颗历史记录 | 各自保留 6 张图和各自的数组 |
| 固定两个工位，对比类型选 IRVR / LIV | 显示每个被固定工位该类型的全部扫描图 |
| 故意在次数 3 的 Action 中只提交两次 | 报告第 3 次没有数据，不生成本颗 Chip 的完整记录 |

注意当前刷新时机：**每颗 Chip 的全部 Action 完成后统一发布**。这份教程让多次扫描保留为多张图，没有改成每次扫描结束马上刷一张。当前工位页会显示最近一颗已发布结果；历史页按选中的 Chip 切换。不会把每颗 Chip 的全部图无限追加在首页。

## 常见问题

| 问题 | 检查 |
| --- | --- |
| 编译提示 pperationRunData 声明缺少 partial | 第 3.1 步未完成 |
| 编译提示重复 IrvrtcanAction / 重复 Action ID | 混入旧单图示例；本教程只使用新的配套文件 |
| 工具箱没有教程动作 | 文件是否复制进 BarChip.Flow；是否重新编译并重启 |
| “图表应用”没有 IRVR | 第 6 步未完成 |
| 首页还是只有一张 LIV | 第 5 步仍保留旧的单图生成代码，或配置未保存同步 |
| 提示缺少曲线节点上下文 | 检查第 4 步的历史接口与当前 Action／扫描上下文是否一致；默认编辑器试运行已建立 Chip／扫描／当前点作用域，自定义非 pperationRunData 工厂仍走通用运行 |
| 配了 3 次但报告第 2 次没数据 | Action 没有循环，或每次都用了默认序号 1 |
| 图有数据但轴/颜色未应用 | 是否保存了类型和应用关系；tourceKey 是否一致；PlotConfigId 是否仍为空 |
| 首页正确，历史/对比不正确 | 第 7 步未完成；不能再用固定 Key == liv 识别类型 |
| 流程次数无效却没有对应卡片 | 次数必须为整数 1–5；修正节点参数后保存 |
| 测试完一次再点开始没反应 | 已完成阶段不能直接重复执行；选择新的待测 Bar 或换新批次 |
| 原来的 LIV 仍然没有数据 | 原真实 Action 尚未扫描回填；先用 LIV 教程模拟动作完成练习 |

图表样式文件与测量历史是两件事。本教程沿用当前会话内的历史记录机制，没有新增重启恢复；也没有替你实现真实设备扫描或新增 IRVR 分档/CtV 字段。

## 本教程的验证记录

已在独立源码副本中按本文代码块应用全部改动，使用配套模拟动作进行验证，没有改动当前工作区的生产代码或设备配置。

- 应用项目和测试项目编译通过。
- 多节点、多次数验证通过：每工位 IRVR 2 次 + LIV 3 次 + 另一个 IRVR 1 次，共 6 张图；包含两个同名 IRVR 节点。
- 两工位各测试两颗 Chip，所有图的测量数据、历史记录和公共应用键完整；LIV / IRVR 对比各显示两工位对应的 6 张图。
- 实际 WPF 页面绘制 IRVR，公共配置线宽变化后多个图同步更新。
- 缺少扫描次数、次数越界、无效数组、数组快照和 Chip 清理检查通过。
- 更新单图测试中的旧键查询后，原有首页公共曲线配置回归检查通过。

真实设备扫描仍由第 11 步接入；这份验证证明教程的图表接入和数据传递可以运行，不代表已经完成 IRVR 的仪器测试算法。

</details>
