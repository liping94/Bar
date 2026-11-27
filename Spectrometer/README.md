# Spectrometer

面向 `net6.0` 的光谱仪接口及基础实现，依赖 `BarChip.Common` 中的条件和结果模型。

`ISpectrometer` 声明初始化、原始波长/功率数据读取、光谱计算及断开连接。当前 `CalcOsaData` 返回 `IAsyncEnumerable<OsaPoint>`；`OsaPoint.PointId` 用于将结果与工位配置的测量点稳定关联。新增驱动和测试替身应遵循当前接口，不再使用旧 `OsaInfo` 类型。

具体型号协议和算法由设备实现。目前 [OsaScanAction](../BarChip.Flow/Actions/OsaScanAction.cs) 从当前工位的点计划取得条件，用模拟器生成 `intensity` 曲线和 `OsaPoint` 指标。接入真实采集时，按工位 Key 使用同一个租约取得光谱仪及所需源表，再用 `AppendCurrentCurvePoints` 和 `RecordPoint` 将实际曲线、指标送入同一运行点。联合设备示例见[运行参数和设备接入](../PROJECT_GUIDE.md#122-从工位取得真实仪表)。

构建：`dotnet build Spectrometer/Spectrometer.csproj`。设备接入后检查采集与释放行为；设备租约见 [硬件层说明](../BarChip.Hardware/README.md)，点位与曲线身份见 [综合说明](../PROJECT_GUIDE.md)。
