# BarChip.Hardware.Abstractions

面向 `net6.0` 的硬件访问契约，供业务动作和运行时共同引用。

`StationDeviceBinding` 用稳定设备 ID 与工位内的键描述绑定，`StationDeviceRequest` 声明一次执行需要的设备。`IStationHardware.AcquireAsync` 返回 `IStationDevicesLease`，调用方用 `GetSourceMeter`、`GetSpectrometer`、`GetMotionController`、`GetOpticalSwitch` 或 `GetElectricalSwitch` 获取该租约内的设备。租约释放独占权，连接生命周期由宿主管理。请求多台设备时把所有请求一次交给 `AcquireAsync`。调用示例见[Action 设备接入](../PROJECT_GUIDE.md#122-从工位取得真实仪表)。

同一工位可以绑定多个同类设备，因此应使用明确的绑定键获取设备，不应依赖显示名称或集合下标。配置和运行快照实现 `IStationHardwareBindings`，动作无需引用 WPF 配置类型。

`IHardwareDriverFactory` 根据设备种类、型号及已打开连接创建驱动。`ITemperatureCalibrationController` 约定温度读取、设定值和输出控制；设备是否支持该接口由实际接入决定。

运行实现见 [BarChip.Hardware](../BarChip.Hardware/README.md)，业务结构见 [综合说明](../PROJECT_GUIDE.md)。构建：`dotnet build BarChip.Hardware.Abstractions/BarChip.Hardware.Abstractions.csproj`。
