# BarChip.Hardware

面向 `net6.0` 的硬件运行时，管理设备连接、驱动创建、独占使用和资源释放。

`HardwareDriverRegistry` 登记源表、光谱仪等驱动工厂。`HardwareRuntimeService` 保存连接和设备占用状态，验证工位请求后申请设备使用权，返回实现 `IStationDevicesLease` 的租约。借用接口限制动作对共享连接生命周期的直接控制。

动作应在一次 `AcquireAsync` 中声明本次需要的设备，并在 `using` / `finally` 中释放租约。连接失败、驱动缺失、设备不存在或已被占用应明确报告，不应偷偷替换为模拟设备。真实测试算法由动作与仪器驱动实现，硬件运行时只协调访问。

界面配置及档位引用检查在 `BarChip.View/Services/HardwareService.cs` 和相关同步服务中；接口契约见 [硬件抽象](../BarChip.Hardware.Abstractions/README.md)，业务链路见 [综合说明](../PROJECT_GUIDE.md)。

构建：`dotnet build BarChip.Hardware/BarChip.Hardware.csproj`。验证：`dotnet run --project BarChip.Hardware.Tests`，使用测试连接和文档示例验证租约、绑定和释放行为。
