# BarChip.Hardware

面向 `net6.0` 的硬件运行时，管理设备连接、驱动创建、独占使用和资源释放。

`HardwareDriverRegistry.CreateBuiltIn()` 读取 `HardwareModelCatalog.BuiltIn` 的特性扫描结果，自动注册源表、光谱仪、光开关和电开关驱动工厂。`HardwareRuntimeService` 保存连接和设备占用状态，验证工位请求后申请设备使用权，返回实现 `IStationDevicesLease` 的租约。借用接口限制动作对共享连接生命周期的直接控制。

光谱仪包含 AQ6370 系列、CY6362D、AE8600 和 MS9740 系列。添加设备时保存型号稳定 ID，首次租用创建驱动，首次光谱操作在借用连接上完成协议初始化。操作入口和扩展步骤见 [Spectrometer](../Spectrometer/README.md)。

新增内置源表时，在 `Instrument` 程序集中为具体驱动标注 `[HardwareModel]`、声明连接方式，实现 `ISourceMeter`（通常继承 `SourceMeter`），并提供 `public 驱动类名(InstrumentOption options)` 构造函数即可，无需修改注册表或 Prism 注册代码。扫描时校验构造约定，错误进入型号目录的 `Diagnostics`，该型号不会进入目录。注册时只编译创建委托；首次申请设备时才执行构造函数，并按连接缓存驱动，构造函数不得打开连接或执行设备命令。

扩展程序集使用 `drivers.RegisterModels(HardwareModelCatalog.Discover(typeof(MySourceMeter).Assembly))` 一次注册扫描到的源表。只扫描明确提供的程序集；使用同一目录填充扩展宿主的型号选择，不扫描所有已加载程序集。型号按稳定 ID 匹配，忽略首尾空白和大小写，重复注册会报错。未实现 `ISourceMeter` 的仪器（例如 DMM）不会注册为源表。

具体驱动在构造函数中直接创建通道，传入父仪器、通道名称和协议地址，`ChannelCount` 就是实际创建的通道数。模式和参数限制由具体通道在 `Configure` 时直接校验；无需规格对象、静态 `Model` 或额外提供器。通道运行状态及访问检查集中在 `SourceMeter`，固定直流通道可以并存，脉冲与扫描保持整机独占。

自动注册表示已有驱动创建和原始命令入口，不代表通道及测量协议已经完成。PSS 三个型号目前可通过 `source.Execute(command)` / `source.Query(queryCommand)` 收发指令，命令须按设备手册填写 ch 地址。三个型号共用系列基类，当前未创建通道，`ChannelCount` 为 0，只表示驱动实现数量，不能据此推断物理通道数。

源表工厂按型号稳定 ID 注册。`Attach(device, connection, connectionMode)` 接管已打开的会话及实际接口，`HardwareDriverContext` 将这些信息交给工厂。内置源表通过内部 `BorrowedInstrumentOption` 复用 `BorrowedCommunication`，与直接传 `LanOption` / `SerialOption` / `VisaOption` 使用同一个配置构造入口。创建驱动不会再次打开设备，释放驱动不会关闭共享会话；断开连接时由运行时统一释放底层资源。

借用层转发实际 `DefaultTimeout`、字节读写、同一把 `SyncRoot`、连接状态与故障通知。它不另建连接，也不使用一份虚构的默认通信配置。驱动原始命令入口直接定义在 `IInstrument`；编码、完整响应及组合事务都由 `InstrumentBase` 负责。

运行时通过 `GetConnectionState` 和 `HardwareConnectionChanged` 向界面报告源表、光谱仪通信及运动控制器的通用连接状态。事件携带 `SessionId`，已退休连接和旧会话的迟到回调不会覆盖新连接。仪器发生响应超时、断线或帧不完整时底层会话进入 `Faulted`，界面显示失败；不自动重发设备命令。先释放租约，再由宿主断开并新建连接和驱动，不能复用故障驱动恢复输出。正常关闭可以重开，已释放的通信对象不能再次使用。

动作应在一次 `AcquireAsync` 中声明本次需要的设备，并在 `using` / `finally` 中释放租约。连接失败、驱动缺失、设备不存在或已被占用应明确报告，不应偷偷替换为模拟设备。真实测试算法由动作与仪器驱动实现，硬件运行时只协调访问。

租约仍以整台设备为单位。通道配置统一使用 `SmuConfiguration`，按 `Configure → Start → ReadResult → Stop` 执行，停止输出和结果消费应在归还租约前完成。扫描和脉冲占用仪器共享触发资源，公开原始命令也受运行占用保护。`IsOutputOffConfirmed=false` 表示不能确认已关闭输出，断线不能替代设备确认。业务层可使用 `SourceMeterMeasurements.Measure` 组合测量及清理，详见 [Instrument](../Instrument/README.md)。

界面配置及档位引用检查在 `BarChip.View/Services/Devices/HardwareService.cs` 和相关同步服务中。接口见[硬件抽象](../BarChip.Hardware.Abstractions/README.md)，通信基类见[硬件基础层](../BarChip.Hardware.Core/README.md)，业务调用见[Action 设备接入](../PROJECT_GUIDE.md#122-从工位取得真实仪表)。

构建：`dotnet build BarChip.Hardware/BarChip.Hardware.csproj`，并通过 `dotnet build BarChip.App/BarChip.App.csproj` 检查应用接入。自动注册回归使用仓库外临时程序，验证后删除；覆盖内置型号映射、扩展程序集发现、缺失或错误构造函数的诊断、注册不创建实例、同型号多设备连接隔离、同连接复用和重连重建、取消与构造失败、借用连接的释放，并用本机 TCP 回环检查 PSS 指令发送和响应返回。实机指令仍须根据设备手册另行验收。

开关设备的型号、TCP/COM 配置、工位回路及流程调用见[开关设备接入与使用](../BarChip.Switches/开关设备接入与使用.md)。
