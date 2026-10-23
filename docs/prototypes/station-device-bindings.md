# 工位多设备原型：按设备 Key 获取

`station-device-bindings.html` 是可离线打开的交互原型，不连接设备、不执行 C#、不读写项目参数文件；保存到页面内存，刷新恢复示例。用户确认的 Key 方案现已接入生产 C# / WPF，正式接口与示例见 [工位设备与流程开发指南](../工位设备与流程开发指南.md)。HTML 保留原型标记，不作为生产设备执行入口。

## 本轮确定的方向

**Key 对应整台设备。** 例如工位配置 `smu1 → 源表 01`、`smu2 → 源表 02`，Action 用 `GetSourceMeter("smu1")` 取得整台源表实例。

- 不做工位通道映射。设备原有的通道 API 与设备 Key 是两层不同概念，通道设计不在本次改动范围内。
- 不新增 `BiasSourceMeter` 等按用途排列的公共接口属性，也不引入工位对每种 Action 的设备分配表。
- 流程节点不保存设备绑定 ID 或设备选择参数；Action / 脚本直接按约定的 Key 获取。
- Key 是调用代码和工位配置之间的公开约定。直接在代码写 `"smu1"` 是本方案有意采用的简单用法，不声称消除了字符串约定。
- Key 与显示别名分开。修改显示别名或更换同类型设备，保持 Key；修改 Key 则必须同步修改使用代码。

## 保持现有项目入口

| 现有实现 | 原型调整 |
| --- | --- |
| `TestSettingView` / `TestSettingViewModel` | 保留左侧工位列表、工位摘要和保存全部 |
| `StationInfoView` / `StationInfoViewModel` | 原弹窗保留名称、前缀、索引；三类设备下拉支持多选，每条设备增加 Key、显示别名及替换入口 |
| `ConditionBaseView` | 保留九个页签和切换工位时的当前页签 |
| `FlowConfigurationView` | 保留流程节点、属性栏和工具栏；正式版自动展示脚本字面量 Key，Action 的实际设备由运行日志显示 |
| `FlowNode.Parameters` | 继续保存执行次数等普通参数；不增加设备绑定参数 |
| 系统设置的硬件管理 | 继续拥有物理设备目录、型号、地址、连接配置 |

默认展示 Liv 扫描（`smu1`）、双源表联合（`smu1`、`smu2`）、光谱测试（`smu1`、`osa1`）。正式代码已接入这些 Key，双源表示例为 `DualSourceAccessAction`，仅演示设备访问，不执行扫描。同一个内置 Action 在相同工位重复使用时，使用同样的 Key。

## 工位配置模型

已新增 `StationInfoBase.DeviceBindings`，每项包含：

| 字段 | 含义 |
| --- | --- |
| `Id` | 内部稳定记录 ID，用于编辑、替换与记录管理；Action 不依赖它 |
| `Key` | 工位内的设备查找键，如 `smu1` |
| `Alias` | 界面显示别名，如“驱动源表” |
| `Kind` | 源表、光谱仪或运动控制 |
| `DeviceId` | 全局硬件目录中的实际设备 ID |

本原型规定 Key 去除首尾空白，非空，最多 64 字符，不含控制字符，同一工位内所有类型之间唯一，采用区分大小写的比较。不同工位可以使用相同 Key 指向各自的实际设备。别名沿用非空、工位内不重复的规则。同一实际设备不得在一个工位重复添加。

Key 不存在、设备不存在或类型不匹配时明确报错，不选择列表第一台。替换同类型实际设备保留 Key 和内部 ID。HTML 对演示数据中的已知引用提供改名/移除保护；正式版只对脚本文本中可识别的字面量引用提供保护，列出涉及的流程节点。编译后的 Action 和动态表达式在申请设备时验证，无需声明特性或额外 Key 清单。

## 已实现的调用接口

保持当前 `AcquireAsync` + `using` 租用方式，使用包含类型和 Key 的设备请求，一次申请同一 Action 所需的全部设备。

```csharp
using var devices = await hardware.AcquireAsync(context, new[]
{
    new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu1"),
    new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu2")
}, cancellationToken);

var meter1 = devices.GetSourceMeter("smu1");
var meter2 = devices.GetSourceMeter("smu2");

// meter1、meter2 是两台源表实例；在 using 范围内分别调用其已有方法。
```

只使用一台时，申请一个 Key 即可。第三台源表只增加工位配置和需要使用它的代码，不新增公共硬件接口属性。脚本继续使用现有 `Context`、`Parameters`、`CancellationToken`、`Hardware` 全局变量；设备 Key 不经节点 `Parameters` 传递。

运行解析路径：**当前工位快照 → 按 Key 查设备配置 → 验证设备类型 → 按实际 DeviceId 租用连接 → 通过同一个 Key 取得设备实例**。

## 正式接入实现位置

1. `StationInfoBase`、`IStationHardwareBindings`、工位编辑及摘要改为支持带 Key 的设备集合。
2. `StationHardwareService` 从执行快照按 Key 解析，验证归属、唯一性、实际设备和类型。
3. `HardwareRuntimeService` 去掉“一至三种不同类型”的限制，支持同类多台；按实际设备 ID 去重和排序加锁，保留取消、失败清理及独占释放规则。
4. `IStationDevicesLease` 增加 `GetSourceMeter(key)` 等统一类型方法，只允许取得本次租用已申请的设备。
5. Liv、光谱及新增多源表 Action 的调用代码采用约定 Key。流引擎仍负责执行和普通参数，无需新增逐节点硬件绑定机制。
6. 原型里内置 Action 的 `devices` 列表只是演示数据。正式版 Action 直接按 Key 申请和获取设备，无需设备声明特性，也不维护额外的 Key 清单。脚本文本通过 Roslyn 自动识别字面量；编译后的 Action 和动态表达式在执行时验证，实际设备名称和地址记录到运行日志。

旧配置已实现迁移：唯一源表为 `smu1`，光谱仪为 `osa1`，运动控制为 `motion1`；新集合（包括显式空集合）不会被旧单值覆盖。旧按类型入口继续兼容，只有该类型唯一时可解析，多台时要求 Key，不自动选第一台。

## 保存和验证

- 工位弹窗编辑草稿，取消 / Escape 丢弃，确定仅合并 `Info`，保留测试条件与流程。
- 保存全部提交到页面内存；未完成流程允许保存。试运行读取当前编辑快照，无需先保存。
- 设备离线可配置，模拟执行时提示未连接；缺失设备可通过替换修复。
- HTML 模拟只展示 Key、别名、设备名称、型号及地址，不代表实际硬件测量。
- 脚本检查只解析示例模板中 `StationDeviceRequest` 和 `devices.Get…` 的字面量 Key；不编译 C#，动态表达式会提示无法解析，不能作为正式运行验证。

页面保持深浅色切换与 1920、1366、768、390 宽度下的布局。验收覆盖 Key 配置、同类多选、单台 / 双台 / 联合解析、别名修改、设备替换、已知引用保护、空值 / 重复 / 缺失 / 类型错误 / 离线提示及键盘取消保存。

正式 WPF 保持原桌面布局，工位弹窗内容滚动、页脚固定；参数页在 1920、1366、1000 宽度验证。生产层自动化覆盖迁移、编辑/保存、双表实例、跨工位隔离、运行快照、脚本执行、只读引用、物理锁及取消释放。测试使用模拟连接，实体仪器测量不属于本次验证。
