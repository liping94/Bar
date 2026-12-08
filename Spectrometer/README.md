# Spectrometer

`SpectrometerBase` 继承通用仪器通信基类 `InstrumentBase`。型号驱动以 C# 发送设备命令，提供单次扫描、A 轨迹读取和 DFB / FP 分析。

| 型号 | 稳定 ID | 连接方式 |
| --- | --- | --- |
| Yokogawa AQ6370 / B / C / D / E | `spectrometer.aq6370` | LAN、GPIB、VXI-11 |
| CY6362D | `spectrometer.cy6362d` | LAN、GPIB、VXI-11 |
| AE8600 | `spectrometer.ae8600` | LAN、GPIB |
| Anritsu MS9740 系列 | `spectrometer.ms9740` | GPIB、VXI-11 |

## 设备添加与调用

在「系统设置 → 硬件配置 → 添加设备」选择「光谱仪」和具体型号，填写该型号支持的通信参数。旧的手填型号记录需要选择目录型号并重新保存。把设备绑定到工位后，用 `lease.GetSpectrometer(key)` 取得驱动。

```csharp
using BarChip.Hardware.Core.Interfaces;
using Spectrometer.Models;

var osa = lease.GetSpectrometer("osa1");
var measurement = await osa.SweepAsync(new SpectrumSweepSettings
{
    CenterWavelengthNm = 1550,
    SpanNm = 20
}, new CommandOptions { CancellationToken = cancellationToken });
```

独立调用时，使用型号驱动和 `LanOption` / `VisaOption` 构造实例，先 `Open()`，用完后释放。首次光谱操作核对设备身份并设定波长与功率输出格式。MS9740 初始化使用绝对值和 10 dB/div 的对数刻度，可通过 `LevelScaleDbPerDivision` 调整。Socket 使用设备面板配置的匿名远程控制端口。GPIB 与 VXI-11 通过项目现有的 NI-VISA 通信。租约内的驱动复用硬件服务打开的连接。

## 扫描和读回流程

1. `ConfigureAsync` 和 `SweepAsync` 先校验参数及型号支持的档位。波长范围可以用中心波长和跨度描述，也可以成对提供起止波长。省略的可选设置沿用仪器当前值。
2. 本次操作取得会话锁。已打开的连接第一次执行光谱操作时，驱动先完成该型号所需的握手，再查询 `*IDN?` 核对型号并初始化格式。可通过 `InitializeAsync` 提前执行这一步。
3. `SweepAsync` 写入参数，启动单次扫描，轮询完成状态，然后在同一事务内读回 A 轨迹和可选的 DFB / FP 分析。初始化、写入、扫描和读回共用默认 60 秒的总时限，可用 `CommandOptions.Timeout` 覆盖。设置 `Analysis = null` 可只读曲线。
4. 从启动扫描到确认完成前若取消操作，驱动会使仍连接的会话失效，由连接所有者负责重连。需要单独写配置、读取现有轨迹或重新分析时，分别调用 `ConfigureAsync`、`ReadSpectrumAsync` 或 `ReadAnalysisAsync`。

AQ6370、CY6362D、AE8600 通过事件寄存器识别扫描完成，分别读取 A 轨迹的波长和功率数组。MS9740 查询扫描状态，通过轨迹起止波长和点数还原波长轴，再与功率数组对齐。

波长和谱宽使用 nm，功率使用 dBm，衰减和 SMSR 使用 dB。仪器缺失的分析指标返回 `null`，无效功率样本为 `NaN`，结果同时包含原始响应。AQ6370 原版和 MS9740 的 DFB 返回缺少独立的中心波长。当前内置 OSA Action 仍使用模拟数据。

## 新增型号

各型号驱动直接继承 `SpectrometerBase`，按设备协议实现配置、扫描和读取。AQ6370、CY6362D 和 AE8600 在内部调用 `TraceCommandProtocol` 来复用远控命令与响应解析。命令差异由各驱动指定。新增型号如需复用这套命令，应核对会话初始化、扫描命令、状态位和返回格式。具体类提供公开的 `InstrumentOption` 构造函数和 `HardwareModel` 特性，声明稳定 ID、显示名和支持的接口。构造函数只接收连接配置，型号目录在离线扫描时读取特性。

协议依据为本地 C++ 驱动 AQ6370 V1.0.10、CY6362D V1.0.4、AE8600 V1.0.03、MS9740 V1.0.9 和应用中间层 V1.0.33。AQ6370E 远控手册 `IM AQ6370E-17EN` 和 MS9740A 远控手册用于核对响应格式与单位。新增型号后构建应用并用实机核对身份、扫描完成状态、两个曲线轴和分析字段。
