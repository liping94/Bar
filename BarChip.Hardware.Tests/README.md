# BarChip.Hardware.Tests

硬件运行时的控制台回归项目。运行 `dotnet run --project BarChip.Hardware.Tests`，失败返回非零退出码。

覆盖工位设备绑定、驱动工厂、共享连接的借用限制、多设备占用与释放，以及运动控制访问。项目直接编译 `docs/examples/StationDeviceActions.cs` 和 `TestSpectrometerDriver.cs`，让接入示例跟随接口变化得到验证。

测试连接和示例光谱驱动用于验证访问链路，不应注册为生产驱动。当前光谱结果契约为 `OsaPoint`。

接口见 [硬件抽象](../BarChip.Hardware.Abstractions/README.md)，实现见 [硬件运行时](../BarChip.Hardware/README.md)。
