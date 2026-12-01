# BarChip.Hardware.Core

面向 `net6.0` 的仪表通信基础库，由 `Instrument` 和 `BarChip.Switches` 复用。公共接口和连接配置位于 `BarChip.Hardware.Core.Interfaces`，通信实现、仪器基类和通信异常位于 `BarChip.Hardware.Core.Implements`，型号特性和连接能力校验位于 `BarChip.Hardware.Core.Metadata`。

| 入口 | 职责 |
| --- | --- |
| [ICommunication](Interfaces/ICommunication.cs) | 字节读写、会话状态、默认超时、同步锁及释放。 |
| [LanOption](Interfaces/LanOption.cs)、[SerialOption](Interfaces/SerialOption.cs) | 构造 TCP 或串口配置。VISA 的 `VisaOption` 位于 Instrument。 |
| [CommunicationFactory](Implements/CommunicationFactory.cs) | 校验选项并创建通信对象，连接由调用方或宿主打开。 |
| [InstrumentBase](Implements/InstrumentBase.cs) | 原始文本命令、查询、完整响应、超时及共享会话锁。 |
| [HardwareModelAttribute](Metadata/HardwareModelAttribute.cs) | 声明稳定型号 ID、显示名称、支持的连接方式。 |

自行创建连接的调用方使用 `CommunicationFactory.Create(option)`，在拥有连接的作用域内管理打开、关闭和释放。PSS BAR 生产 Action 从 `IStationHardware` 借用已连接设备，连接和占用由 Hardware 管理。新增驱动可在 `InstrumentBase` 扩展命令编码、结束符及具体协议，提供接收 `InstrumentOption` 的公共构造函数，并用 `HardwareModel` 声明型号。建立连接和发送指令使用显式运行入口。

新增源表见 [Instrument](../Instrument/README.md)，新增光开关或电开关见[开关驱动接入](../BarChip.Switches/开关设备接入与使用.md)，注册与重连见[硬件运行时](../BarChip.Hardware/README.md)。
