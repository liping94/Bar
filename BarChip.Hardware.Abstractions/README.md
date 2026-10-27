# BarChip.Hardware.Abstractions

面向 `net6.0` 的硬件访问契约，供业务动作和运行时共同引用。

`StationDeviceBinding` 用稳定设备 ID 与工位内的键描述绑定，`StationDeviceRequest` 声明一次执行需要的设备。`IStationHardware.AcquireAsync` 返回 `IStationDevicesLease`，调用方通过租约取得源表、光谱仪或运动控制接口，并在使用结束后释放。

同一工位可以绑定多个同类设备，因此应使用明确的绑定键获取设备，不应依赖显示名称或集合下标。配置和运行快照实现 `IStationHardwareBindings`，动作无需引用 WPF 配置类型。

`IHardwareDriverFactory` 根据设备种类、型号及已打开连接创建驱动。`ITemperatureCalibrationController` 约定温度读取、设定值和输出控制；设备是否支持该接口由实际接入决定。

运行实现见 [BarChip.Hardware](../BarChip.Hardware/README.md)，业务结构见 [综合说明](../PROJECT_GUIDE.md)。构建：`dotnet build BarChip.Hardware.Abstractions/BarChip.Hardware.Abstractions.csproj`。
