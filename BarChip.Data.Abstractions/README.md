# BarChip.Data.Abstractions

面向 `net6.0` 的数据库契约。`IDatabaseServiceFactory` 按 `DatabaseProvider` 和连接名称创建固定连接的 `IDataService`；业务用泛型方法操作实体。

`Storage.cs` 定义仓储、会话、查询、分页、索引、JSON 列和长文本列等接口及特性。`JsonColumn` 序列化复杂对象，`TextColumn` 原样保存长字符串。会话回调将一组操作绑定到同一受控会话；调用方不应在回调内重新进入外层服务。实体主键、字段和查询表达式受实现层的校验约束。

应用注册工厂，具体业务决定连接选择和写入时机。该契约不包含“测试完成后自动保存”的约定。

完整示例与支持范围见 [数据库使用说明](../BarChip.Data/README.md)。构建：`dotnet build BarChip.Data.Abstractions/BarChip.Data.Abstractions.csproj`。

## 声明式测量集合

业务端通过 `EnsureEntityAsync<T>` 请求检查或创建映射。现有 SQL 表新增标量列时由部署方显式调整表结构。点集合通过 `JsonColumn` 映射到已有载荷列，集合声明和序列化规则由 Common 定义。见[单值与集合的存储示例](../PROJECT_GUIDE.md#10-新增字段与测量点)。

ResultItem 的可扩展点集合统一写入 MeasurementData JSON 列，强类型集合使用 NotMapped、JsonIgnore。集合和指标用稳定 Id 保存，新增集合不增加数据库列，Snapshot 自动复制数据属性。现有数据库不会自动迁移或删除旧列。详见 [从零接入测量集合](../BarChip.View/分档扩展与集合来源接入说明.md)。
