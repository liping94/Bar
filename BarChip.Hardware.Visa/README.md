# BarChip.Hardware.Visa

基于现代 IVI VISA.NET（`IviFoundation.Visa` + `NationalInstruments.Visa`）的独立传输层扩展库，为 `BarChip.Hardware.Core`、`Spectrometer` 和 `Instrument` 提供 **GPIB**、**VXI-11 (`TCPIP::...::INSTR`)** 与 **USB-TMC (`USB::...::INSTR`)** 等 VISA 消息会话能力，并支持硬件带外清除（Device Clear）与在线资源扫描。

## 为什么单独拆分

将 VISA 托管与运行时依赖从通用仪控核心和业务设备驱动中解耦后：
- 仅使用网口 TCP Socket 或串口直连的外部用户无需引入 VISA 程序集或安装 VISA 运行时；
- 需要通过 GPIB、VXI-11 或 USB-TMC 连接设备时，只需额外引用本库并确保运行环境已安装兼容的 VISA 运行时（如 NI-VISA 或 Keysight IO Libraries）。

## 会话路由策略

内部 `VisaSessionManager` 在调用 `Ivi.Visa.GlobalResourceManager` 或 `NationalInstruments.Visa.ResourceManager` 之前，会先通过 `NativeLibrary.TryLoad` 预检本机 `visaConfMgr.dll` 与 NI-VISA（`nivisa64.dll` / `visa32.dll`）原生库是否可用：
- 若 IVI Shared Components 可用，优先通过厂商中立的 `GlobalResourceManager` 打开与枚举设备，失败时自动回退至 `NationalInstruments.Visa.ResourceManager`；
- 若未安装 IVI Shared Components，则直接跳过 `GlobalResourceManager`（避免 `Ivi.Visa.ConflictManager` 初始化失败后在 GC 终结器线程再次 P/Invoke `visaConfMgr.dll` 导致进程崩溃），在 NI-VISA 可用时直接走 NI-VISA；
- 若本机未安装任何 VISA 运行时，则 `VisaResourceDiscovery.TryFindResources` 会直接返回 `false` 并输出明确的 `DllNotFoundException`，不抛出首次异常（First-Chance Exception）。

## 核心类型

- `VisaOption`：继承自 `InstrumentOption`，支持通过静态方法快速构造配置：
  - `VisaOption.FromGpib(address: 1, board: 0)`
  - `VisaOption.FromVxi11("192.168.1.10")`
  - `VisaOption.FromUsb(vendorId: "0x05E6", productId: "0x2601", serialNumber: "1234567")`
  - `VisaOption.FromResource("GPIB0::1::INSTR")`
- `VisaCommunication`：基于 `IMessageBasedSession` 与零拷贝 `RawIO` 的字节传输实现，保留原生 EOI/EOM 消息边界、缓存超时与结束符状态，并实现 `SupportsClear => true` 与带外 `Clear()`。
- `VisaResourceDiscovery`：提供 `FindResources`、`FindGpibResources`、`FindUsbTmcResources`、`FindVxi11Resources`、`FindSerialResources` 与无异常的 `TryFindResources` 资源扫描入口。
- `VisaResourceUtil`：生成并校验标准 GPIB、VXI-11、USB-TMC 和 ASRL VISA 资源描述符。
