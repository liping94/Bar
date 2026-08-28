# ProcessModule 工位模块说明

这个模块用于描述工业软件中的“工位”和“工位组”。

它的核心目标是：

1. 用一个常量或配置控制工位数量。
2. 让单个工位可以像对象属性一样方便访问。
3. 保持单工位、工位组、工位管理三层职责清晰。

---

## 一、模块结构

### 1. `WorkStation`

单个工位实体，负责：

- 保存工位编号 `StationNo`
- 保存工位模式 `StationMode`
- 保存工位标识 `Prefix`
- 维护动作列表 `Actions`
- 执行流程 `RunAsync`
- 取消流程 `Cancel`
- 复位 `Reset`

### 2. `StationLine`

工位组容器，负责：

- 按数量创建工位
- 按编号快速访问工位
- 提供 `Station1`、`Station2`、`Station3`
- 提供索引访问 `line[1]`

### 3. `StationManager`

工位管理器，负责：

- 注册工位
- 按模式、前缀、编号查找工位
- 批量运行工位
- 批量取消工位
- 批量复位工位

---

## 二、核心概念

### 1. `StationNo`

工位编号，从 `1` 开始。

例如：

- `1` 表示第一个工位
- `2` 表示第二个工位
- `3` 表示第三个工位

### 2. `StationMode`

工位模式，当前示例中有：

- `Left`
- `Right`

### 3. `Prefix`

工位前缀，用来区分工位类型或区域，例如：

- `H`
- `N`

### 4. `StationContext`

工位运行上下文，动作之间共享数据时使用。

### 5. `Action`

工位执行的步骤。每个动作实现 `IStationAction`，并通过 `WorkStation.AddAction()` 追加到工位中。

---

## 三、快速开始

### 1. 创建工位组

```csharp
const int StationCount = 3;

var line = StationLine.Create(StationMode.Left, StationCount, "H");
```

这会创建 3 个工位：

- `line.Station1`
- `line.Station2`
- `line.Station3`

如果数量大于 3，继续用索引访问即可：

```csharp
var station4 = line[4];
```

### 2. 给工位添加动作

```csharp
line.Station1.AddAction(new LoadingAction());
line.Station1.AddAction(new UnloadingAction());

line.Station2.AddAction(new LoadingAction());
line.Station2.AddAction(new UnloadingAction());
```

### 3. 注册到管理器

```csharp
var manager = new StationManager();
manager.AddStations(line);
```

### 4. 运行全部工位

```csharp
var results = await manager.RunAllAsync();
```

### 5. 单独获取某个工位

```csharp
var station1 = manager.GetStation(StationMode.Left, "H", 1);
var station2 = manager.GetStation(StationMode.Left, "H", 2);
```

---

## 四、推荐使用方式

### 方式一：工位数量固定

适合设备结构固定、站数不常变的场景。

```csharp
const int StationCount = 2;
var line = StationLine.Create(StationMode.Left, StationCount, "H");
```

### 方式二：工位数量来自配置

适合后续可能扩展站数的场景。

```csharp
var stationCount = appSettings.StationCount;
var line = StationLine.Create(StationMode.Left, stationCount, "H");
```

---

## 五、事件和结果

### 1. 状态变化事件

```csharp
station.StatusChanged += (_, e) =>
{
    Console.WriteLine($"{e.StationMode}-{e.StationNo} 状态从 {e.OldStatus} 变为 {e.NewStatus}");
};
```

### 2. 动作开始事件

```csharp
station.ActionStarted += (_, e) =>
{
    Console.WriteLine($"工位 {e.StationNo} 开始执行动作：{e.Action.Name}");
};
```

### 3. 动作完成事件

```csharp
station.ActionCompleted += (_, e) =>
{
    Console.WriteLine($"工位 {e.StationNo} 动作完成：{e.Action.Name}，结果：{e.Result?.Message}");
};
```

### 4. 运行结果

`StationRunResult` 会记录：

- `StationMode`
- `StationNo`
- `Prefix`
- `FinalStatus`
- `History`
- `Message`
- `ErrorCode`
- `ErrorMessage`

---

## 六、动作示例

```csharp
using ProcessModule.Actions;

// 项目里已经内置了两个动作：
// - LoadingAction
// - UnloadingAction
//
// 如果你要扩展新动作，可以继续继承 ActionBase。
```

使用时：

```csharp
var station = line.Station1;
station.AddAction(new LoadingAction());
```

---

## 七、完整示例

```csharp
const int StationCount = 3;

var line = StationLine.Create(StationMode.Left, StationCount, "H");

foreach (var station in line)
{
    station.StatusChanged += (_, e) =>
    {
        Console.WriteLine($"{e.Prefix}-{e.StationNo}: {e.OldStatus} -> {e.NewStatus}");
    };
}

line.Station1.AddAction(new LoadingAction());
line.Station1.AddAction(new UnloadingAction());

line.Station2.AddAction(new LoadingAction());
line.Station2.AddAction(new UnloadingAction());

line.Station3.AddAction(new LoadingAction());

var manager = new StationManager();
manager.AddStations(line);

var results = await manager.RunAllAsync();

foreach (var result in results)
{
    Console.WriteLine($"工位 {result.StationNo} 最终状态：{result.FinalStatus}");
}
```

---

## 八、设计约束

1. 工位编号从 `1` 开始。
2. 同一个 `StationMode + Prefix + StationNo` 必须唯一。
3. 工位运行时不建议再动态添加动作。
4. `Station1`、`Station2`、`Station3` 是便捷属性。
5. 如果工位数可能超过 3，请优先使用 `line[n]`。

---

## 九、适合的扩展方向

- 把 `StationCount` 放到配置文件中
- 给 `StationLine` 增加命名访问
- 给 `StationManager` 增加按业务分组查询
- 给 `StationContext` 增加强类型封装
