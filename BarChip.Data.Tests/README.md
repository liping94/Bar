# BarChip.Data.Tests

统一数据库服务的控制台契约验证项目。运行 `dotnet run --project BarChip.Data.Tests`，失败返回非零退出码。

`DataServiceTests.cs`、`DatabaseFactoryTests.cs` 验证固定连接工厂、实体映射、主键、索引、JSON 列、查询、批量操作、会话与错误处理。默认使用隔离的本地测试数据；外部数据库的完整连接与行为还取决于相应环境配置。

公共契约见 [BarChip.Data.Abstractions](../BarChip.Data.Abstractions/README.md)，支持范围及调用示例见 [数据库使用说明](../BarChip.Data/README.md)。
