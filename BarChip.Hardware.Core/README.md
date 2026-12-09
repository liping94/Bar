# BarChip.Hardware.Core

面向 `net6.0` 的仪表通信基础库，由 `Spectrometer`、`BarChip.Hardware.Visa`、`Instrument` 和 `BarChip.Switches` 复用。公共接口和连接配置位于 `BarChip.Hardware.Core.Interfaces`，通信实现、仪器基类和通信异常位于 `BarChip.Hardware.Core.Implements`，型号特性和连接能力校验位于 `BarChip.Hardware.Core.Metadata`。

| 入口 | 职责 |
| --- | --- |
| [ICommunication](Interfaces/ICommunication.cs) | 字节读写、会话状态、默认超时、同步锁、可选带外 `SupportsClear`/`Clear` 及释放。 |
| [LanOption](Interfaces/LanOption.cs)、[SerialOption](Interfaces/SerialOption.cs) | 构造 TCP Socket（支持可选 `DeadSocketTerminationPort` 清理僵死会话）或 Windows COM 串口配置。 |
| [CustomCommunicationOption](Interfaces/CustomCommunicationOption.cs) | 允许外部项目注入自定义 `ICommunication` 实现或工厂（如第三方 VISA 或测试替身）。 |
| [InstrumentTraceEvent](Interfaces/InstrumentTraceEvent.cs) | 记录命令发送、响应接收与异常耗时，供 `InstrumentBase.TraceHandler` 订阅。 |
| [CommunicationFactory](Implements/CommunicationFactory.cs) | 校验选项并创建通信对象，连接由调用方或宿主打开。 |
| [InstrumentBase](Implements/InstrumentBase.cs) | 原始文本命令、查询、64 KiB 复用读缓冲、超时、共享会话锁、`ClearDevice` 带外清除、故障重连与收发日志跟踪。 |
| [HardwareModelAttribute](Metadata/HardwareModelAttribute.cs) | 声明稳定型号 ID、显示名称、支持的连接方式（含 `Tcp`、`Serial`、`Gpib`、`Vxi11`、`UsbTmc`）。 |

基于现代 IVI VISA.NET（`IviFoundation.Visa` + `NationalInstruments.Visa`）的 `VisaOption`、`VisaCommunication` 与 `VisaResourceDiscovery` 位于独立扩展包 [BarChip.Hardware.Visa](../BarChip.Hardware.Visa/README.md)。

自行创建连接的调用方使用 `CommunicationFactory.Create(option)` 或具体驱动的 `Open()` / `Reconnect()` 管理连接生命周期；若 `InstrumentOption.CanRecreateCommunication` 为 `false`（如 `BorrowedInstrumentOption` 借用连接），则禁止在驱动内部重连，仍由宿主负责会话重建。

新增源表见 [Instrument](../Instrument/README.md)，新增光谱仪见 [Spectrometer](../Spectrometer/README.md)，新增光开关或电开关见[开关驱动接入](../BarChip.Switches/开关设备接入与使用.md)，注册与重连见[硬件运行时](../BarChip.Hardware/README.md)。
