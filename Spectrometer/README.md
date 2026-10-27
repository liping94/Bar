# Spectrometer

面向 `net6.0` 的光谱仪接口及基础实现，依赖 `BarChip.Common` 中的条件和结果模型。

`ISpectrometer` 声明初始化、原始波长/功率数据读取、光谱计算及断开连接。当前 `CalcOsaData` 返回 `IAsyncEnumerable<OsaPoint>`；`OsaPoint.PointId` 用于将结果与工位配置的测量点稳定关联。新增驱动和测试替身应遵循当前接口，不再使用旧 `OsaInfo` 类型。

具体型号协议和算法需要由设备实现补充。`BarChip.Flow/Actions/OsaScanAction.cs` 当前演示按工位键联合申请源表与光谱仪，不代表完整光谱扫描算法已完成。

构建：`dotnet build Spectrometer/Spectrometer.csproj`；接入链路由 `BarChip.Hardware.Tests` 验证。设备租约见 [硬件层说明](../BarChip.Hardware/README.md)，点位与曲线身份见 [综合说明](../PROJECT_GUIDE.md)。
