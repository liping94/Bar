# Instrument.Tests

仪器层的控制台回归项目。运行 `dotnet run --project Instrument.Tests`，失败返回非零退出码。

使用测试通信对象验证源表及数字万用表的命令生成、参数检查、测量解析和生命周期；源表专项覆盖型号目录发现、四类档位、单位转换、精度与能力校验。测试通过不代表现场设备协议已经完成实机验收。

设备抽象和新增型号方式见 [Instrument](../Instrument/README.md)，档位与条件引用的整体关系见 [综合说明](../PROJECT_GUIDE.md)。
