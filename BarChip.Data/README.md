# 多数据库存储使用说明

**业务构造函数注入 `IDatabaseServiceFactory`，自行调用 `Create(DatabaseProvider.SQLite)` 选择连接，获得统一的 `IDataService`。应用只注册工厂接口；每个创建的实例固定对应一个连接，通过泛型方法操作不同实体。**

SQLite、SQL Server、Oracle 使用 SqlSugar，LiteDB 使用自身引擎，统一通过 `IDataService` 的泛型方法访问，并支持公共实体特性。测试结果直接使用现有 `ResultItem`，不再创建额外的结果记录类型。写入时机由业务调用方决定；旧自动入库已经移除，生产页面保留本次运行统计。

## 1. 注入工厂接口，由业务选择连接

```csharp
using BarChip.Data.Abstractions;
using BarChip.Common.Models;

public sealed class YourService
{
    private readonly IDataService _data;

    public YourService(IDatabaseServiceFactory factory)
    {
        // 由当前业务选择连接，也可以在业务方法中按需调用 Create。
        _data = factory.Create(DatabaseProvider.SQLite);
    }

    // 写入时机由你决定。
    public Task SaveAsync(ResultItem resultItem, CancellationToken cancellationToken = default)
        => _data.InsertAsync(resultItem.Snapshot(), cancellationToken);

    // 同一个连接也支持其它符合映射规则的实体。
    public Task SaveEntityAsync<T>(T entity) where T : class, new()
        => _data.InsertAsync(entity);
}
```

业务代码只依赖 `BarChip.Data.Abstractions` 中的工厂接口和数据接口；不需要依赖 `DatabaseServiceFactory` 实现，也不用从容器解析具体类。需要运行时选库时，可以保存注入的工厂接口，在所需位置调用 `Create`。

## 2. 同一工厂创建不同连接

下面的 `factory` 是构造函数注入的 `IDatabaseServiceFactory`，工厂从配置中查找枚举对应的连接：

```csharp
IDataService sqlite = factory.Create(DatabaseProvider.SQLite);
IDataService lite = factory.Create(DatabaseProvider.LiteDB);
IDataService sqlServer = factory.Create(DatabaseProvider.SqlServer);
IDataService oracle = factory.Create(DatabaseProvider.Oracle);
```

需要先在配置中提供对应类型的连接；未配置时明确报错。SQLite / SQL Server / Oracle 创建 `SqlSugarDataService`，LiteDB 创建 `LiteDbDataService`，对业务统一返回 `IDataService`。不同实例可以同时使用；同一个实例的所有实体操作都使用它创建时选定的连接，不会随实体类型切库。

创建后可以直接查看 `data.Provider` 和 `data.ConnectionName`，确认数据库类型与配置连接名。也支持同步写入：

```csharp
_data.Insert(resultItem.Snapshot());
// 等同于显式指定实体类型：
// _data.Insert<ResultItem>(resultItem.Snapshot());
```

`Snapshot()` 捕获当前测量值及独立的光谱点数组，避免后续测试修改正在保存的数据。同一对象的快照保留同一 `Id`；重复插入同一 ID 会抛出 `DuplicateKeyException`。更新已有结果调用 `Update` / `UpdateAsync`；新结果使用新对象或分配新 ID。复测覆盖、保留历史及写入时机由业务决定。

首次部署时，在你选择的初始化位置创建表/集合一次：

```csharp
await data.EnsureEntityAsync<ResultItem>();       // data 是 factory.Create(...) 返回的 IDataService
// 已由迁移或管理员建表时，也可只检查：
await data.EnsureEntityAsync<ResultItem>(createIfMissing: false);
```

无需每次插入都初始化。服务注册和注入本身不会建库、建表或保存数据；应用目前没有自动调用上述初始化或保存方法。

## 3. 配置连接字符串

应用读取可执行文件目录的 `database.json`。源文件是 `BarChip.App/database.json`，构建和发布时自动复制。完整四库示例见 [database.example.json](database.example.json)。

```json
{
  "Database": {
    "DefaultConnection": "LocalSqlite",
    "Connections": {
      "LocalSqlite": {
        "Provider": "SQLite",
        "ConnectionString": "Data Source=%LOCALAPPDATA%\\Pss\\Storage\\ProductionRecords.db",
        "CommandTimeoutSeconds": 30
      },
      "LocalLite": {
        "Provider": "LiteDB",
        "ConnectionString": "Filename=%LOCALAPPDATA%\\Pss\\Storage\\Results.litedb;Connection=Direct"
      },
      "FactorySql": {
        "Provider": "SqlServer",
        "ConnectionString": "Server=YOUR_SERVER;Database=YOUR_DATABASE;Integrated Security=True;Encrypt=True"
      },
      "FactoryOracle": {
        "Provider": "Oracle",
        "ConnectionString": "Data Source=YOUR_HOST:1521/YOUR_SERVICE;User Id=YOUR_USER;Password=REPLACE_VIA_ENVIRONMENT"
      }
    }
  }
}
```

`Create(DatabaseProvider.SQLite)` 只查找 SQLite 连接；其它枚举同理。上面配置中每种类型只有一个连接，可以仅传枚举创建。`DefaultConnection` 仅在你主动调用 `factory.CreateDefault()` 时生效；应用启动不调用它，也不会自动为业务选库。它不会覆盖显式传入的枚举或改变已创建实例。

也可以只保留一个名为 `Main` 的连接，更换其 `Provider` 和 `ConnectionString`；连接名只是配置中的标识，不决定数据库类型。

如果同一种数据库配置了多个连接，例如两个 SQLite 文件，则在创建时加上连接名：

```csharp
IDataService production = factory.Create(DatabaseProvider.SQLite, "LocalSqlite");
IDataService archive = factory.Create(DatabaseProvider.SQLite, "ArchiveSqlite");
```

`ArchiveSqlite` 需要在 `Connections` 中另行配置。工厂不会在同类型多个连接之间猜测；仅传枚举会提示列出连接名。连接名不区分大小写，传入的枚举必须与该连接的 `Provider` 一致。旧的 `EntityConnections` 配置已移除。

- 显式调用 `Create(provider)` 无需默认连接。`CreateDefault()` 在只有一个连接时可省略 `DefaultConnection`；多个连接时需配置默认连接。
- 配置在服务启动时固定，修改后需重启。切换数据库不会自动迁移或同步旧数据，也不会在连接失败后切库。
- 未使用的连接不会打开。本地路径支持 `%LOCALAPPDATA%` 等环境变量；相对路径相对于应用目录。
- SQLite 和 LiteDB 应使用各自的文件，不同连接不能重复指向同一个本地文件。
- `CommandTimeoutSeconds` 默认 30，作用于关系库命令；SQLite 的锁等待为 5 秒。
- SQL Server 数据库、Oracle 用户及访问权限需预先建立。程序使用连接账号默认 schema，不创建服务器或登录账号。
- 配置文件缺失时使用原 SQLite 默认路径；配置损坏或类型错误时明确报错。

支持环境变量覆盖配置：

```powershell
$env:PSS_BAR_Database__DefaultConnection = 'LocalLite'
$env:PSS_BAR_Database__Connections__FactoryOracle__ConnectionString = 'Data Source=HOST:1521/SERVICE;User Id=USER;Password=YOUR_PASSWORD'
```

环境变量需要存在于启动应用的进程环境中。不要把实际密码提交到仓库；驱动错误只报告连接名及必要的错误编号。

## 4. 查询、更新、删除和批量写入

以下 `data` 都是你通过注入的工厂接口调用 `Create` 获得的 `IDataService`，固定使用 `data.Provider` / `data.ConnectionName` 对应的数据库。插入、更新和批量方法可从参数推断 `T`；按主键读取、删除和无参数计数等方法显式指定实体类型即可。

```csharp
ResultItem? stored = await data.GetByIdAsync<ResultItem>(id);

var page = await data.QueryAsync(new QuerySpec<ResultItem>
{
    Predicate = item => item.Ith != null && item.Ith >= 10,
    OrderBy = item => item.Ith!,
    Descending = true,
    Offset = 0,
    Limit = 50
});

long count = await data.CountAsync<ResultItem>(item => item.Pout > 20);

bool updated = await data.UpdateAsync(snapshot);
int changed = await data.UpdateWhereAsync<ResultItem>(
    item => item.Id == id,
    item => new ResultItem { Vop = 2.5 });

bool deleted = await data.DeleteAsync<ResultItem>(id);

await data.InsertManyAsync(snapshots);
```

这些方法均有对应同步版本：`GetById`、`Query`、`Count`、`Update`、`UpdateWhere`、`Delete`、`InsertMany`。

主键属性由实体上的 `[Key]` 自动识别，读取和删除传入的 ID 类型必须与主键属性一致，例如 `ResultItem` 使用 `Guid`。无需在接口类型上声明主键泛型参数；类型不匹配会明确报错。

批量写入使用一个事务，内部按 200 条分块；任意一条失败会回滚整批，可传入逐条枚举的数据源。调用完成前不要并发修改传入的对象或集合。

`Update` 在目标不存在时返回 `false`，不会自动插入。`UpdateWhere` 只更新初始化器指定的普通属性，不能修改主键、JSON 或使用依赖原值的计算表达式。JSON 更新请读取实体、修改后调用 `Update`。

查询支持普通字段比较、`&&` / `||` / `!`、空值判断、常量集合 `Contains` 和单字段排序。不支持字符串方法、JSON 内部查询、导航属性、跨表关联和数据库专用函数；不支持的表达式抛出 `UnsupportedQueryException`，不会在内存里悄悄扫描全表。

有分页但未指定排序时按主键排序。非唯一字段同值记录的顺序由数据库决定；需要稳定分页时使用唯一字段。没有 `Limit` 的 `Query` 返回全部匹配结果，大范围导出可逐条读取：

```csharp
await data.VisitAsync(
    new QuerySpec<ResultItem> { Predicate = item => item.Ith >= 10 },
    item => WriteToExport(item));
```

访问回调在工作线程同步执行，不要在其中直接操作 WPF 控件、使用异步回调或发起同一服务的其它数据库操作。

## 5. 注册与生命周期

应用已经完成这些注册：

```csharp
var options = DatabaseConfiguration.Load();
var factory = new DatabaseServiceFactory(options);
containerRegistry.RegisterInstance(options);
containerRegistry.RegisterInstance<IDatabaseServiceFactory>(factory);
```

应用通过 `RegisterInstance<IDatabaseServiceFactory>` 注册单例工厂，业务只在构造函数中声明这个接口。具体连接由业务调用 `Create` 决定；没有全局预选的 `IDataService` 注册，也没有按实体类型注册。新增实体无需改动注册代码。`IDatabaseServiceFactory`、`IDataService` 和公共映射特性位于 `BarChip.Data.Abstractions`；实现位于 `BarChip.Data`，`ResultItem` 保留在 `BarChip.Common`。

工厂接口包含 `Create(DatabaseProvider provider, string? connectionName = null)` 和可选的 `CreateDefault()`，单元测试可替换为自己的工厂实现。

工厂按连接名复用实例：对同一连接重复调用 `Create` 返回同一个服务，避免 LiteDB Direct 模式重复打开同一文件。工厂注册、构造注入及 `Create` 本身不建立物理连接；首次数据操作或 `CheckConnectionAsync()` 才连接。需要记录当前连接时，可在业务选择之后记录 `data.Provider` 和 `data.ConnectionName`。

每次数据操作内部创建和释放会话。应用启动处持有具体工厂，退出时负责 `Dispose`，释放全部连接；业务不要释放注入的工厂或 `Create` 返回的共享实例。工厂接口不暴露释放方法，生命周期由应用管理。独立使用时也应保持具体工厂存活至操作结束。手动释放某数据服务后，工厂下一次 `Create` 会重新创建，但旧引用仍不可使用。

独立程序不使用容器时：

```csharp
using var factory = new DatabaseServiceFactory(DatabaseConfiguration.Load());
IDataService data = factory.Create(DatabaseProvider.SQLite);
await data.EnsureEntityAsync<ResultItem>();
await data.InsertAsync(resultItem.Snapshot());
```

异步方法将完整的同步数据库操作调度到后台线程，LiteDB 事务始终在同一线程完成。取消令牌可取消尚未调度执行的工作，不承诺中途打断同步驱动命令。同一连接的操作串行执行，不同连接可以并行；SQL 客户端按会话释放，LiteDB 实例由服务持有到退出。

## 6. 公共特性

实体使用 `System.ComponentModel.DataAnnotations`、`System.ComponentModel.DataAnnotations.Schema` 和 `BarChip.Data.Abstractions` 的公共特性，不需要同时标注 Sugar/Bson 特性。

| 特性 | 行为 |
| --- | --- |
| `[Table("Name")]` | 关系表/文档集合名，缺省使用类型名 |
| `[Key]` | 必须且只能有一个；支持 Guid、string、int、long，由调用方赋值 |
| `[Column("Name")]` | 字段名；LiteDB 主键固定映射 `_id` |
| `[NotMapped]` | 忽略临时、计算或界面属性 |
| `[Required]`、`[MaxLength(n)]` | 写入时统一校验，并用于关系库建表 |
| `[DatabaseIndex(Unique = true)]` | 普通非 JSON 属性的单字段索引 |
| `[JsonColumn]` | 数组、列表、字典或嵌套对象整体序列化保存和还原 |

现有 `ResultItem` 已标记 `[Table("ResultItems")]`、`[Key] Id` 和 `[JsonColumn] OsaPoints`。测量值按普通字段保存，光谱点数组整体保存，包括点位 ID、中心波长、峰值功率、边模抑制比。没有新增 Chip、Bar、工位或测试时间字段。

实体需要公共无参构造函数，映射属性需要公共读写。不支持复合主键、自增主键、专有 `Column.TypeName`、`Table.Schema` 或自动处理表关联。普通字段支持字符串、布尔、有符号整数、byte、浮点数、decimal、枚举、GUID、时间、字节数组及可空形式。

`DateTime` 必须有明确时区；DateTime/DateTimeOffset 按 UTC ticks 保存，读取为 UTC，保留亚毫秒精度但不保留原偏移值。JSON 按声明类型还原，关闭类型名称元数据，不自动猜测接口型多态实现。JSON 内部不参与通用查询、排序或索引。

普通字符串未标注长度时上限为 2000，字符串主键为 128，所有引擎均在写入前校验。排序规则、可空唯一索引和 Oracle 空字符串视为 NULL 等行为仍遵循各数据库规则。

`EnsureEntity` / `EnsureEntityAsync` 仅创建缺失表/集合及索引，并校验已有关系表的字段和主键，不自动删除、重命名或转换字段。修改既有结构需显式迁移；`createIfMissing: false` 仅检查。

## 7. 多操作事务

批量插入已经自带事务。需要组合其它多项操作时，通过同一个 `IDataService` 的 `ExecuteAsync` 执行，事务仍固定在该实例的连接中：

```csharp
await data.ExecuteAsync(session =>
{
    var results = session.GetRepository<ResultItem>();
    results.Insert(firstResult);
    results.Insert(secondResult);
    return true;
}, transaction: true);
```

这里的会话仓储只能在当前回调内同步使用，不参与 DI 注册。不要把它带出回调、跨线程使用、返回 Task，或在回调内再次调用数据服务或工厂。`ExecuteAsync` 会在工作线程执行完整事务。

同一 session 获取的不同实体仓储共享该实例的连接；不提供跨实例事务或数据同步。DDL 应在事务开始前完成。批量操作在外层事务中失败后，即使捕获异常，外层事务仍会回滚。

## 8. 原来的写入位置及当前行为

原自动写入链路：

1. `OperationExecutionService.ChipLoopAction` 完成当前工位的一颗 Chip，捕获并上报 `OperationChipMeasurement`。
2. `OperationViewModel.Run.cs` 的 `Callback<OperationChipMeasurement>` 曾构造 `ProductionTestRecord`，调用 SQLite `Append()`，成功后再调用 `RecordMeasurement()` 更新界面。
3. 整根 Bar 所有工位完成后，曾调用 `MarkBarCompleted()` 更新数据库。

旧存储接口、额外结果记录类型、SQLite 专用实现、自动写入及写失败重试按钮均已移除。上述回调现在只更新界面和 `SessionProductionStatistics`。图表、分档、CSV 所需运行时对象保留。账号权限继续使用原权限模块的 LiteDB。

已有 `ProductionRecords.db` 及历史表不会被删除、读取或迁移。你显式初始化时会创建 `ResultItems` 表/集合，显式调用数据服务时才保存结果。生产页统计仅针对本次运行，重启后不加载旧数据库统计。

## 9. 验证

```powershell
dotnet run --project BarChip.Data.Tests/BarChip.Data.Tests.csproj
dotnet run --project BarChip.View.Tests/BarChip.View.Tests.csproj -- --filter DataService
dotnet run --project BarChip.View.Tests/BarChip.View.Tests.csproj -- --filter ProductionSession
```

数据层在隔离的临时 SQLite/LiteDB 文件中验证工厂接口枚举选择、实例连接身份、同类型多连接消歧、类型不匹配报错、实例复用/释放及 `IDataService` 的完整泛型契约。覆盖不同实体固定写入同一连接、相同实体在不同实例之间隔离、环境变量、ResultItem/JSON、批量回滚、取消操作及重启。页面测试仅注册 `IDatabaseServiceFactory`，在没有默认连接的情况下解析业务对象，由同一个调用方选择 SQLite 和 LiteDB 并验证数据隔离。

使用 .NET 6、SqlSugarCore 5.1.4.221、LiteDB 5.0.21。SQL Server / Oracle 仅在提供专用测试连接后运行服务器契约；未提供连接时显示 `[SKIP]`，不代表验证通过。测试创建 `BarDataContractTests` 和 `ResultItems`，只清理本次测试插入的数据，保留表。

```powershell
$env:PSS_BAR_TEST_SQLSERVER = 'Server=TEST_HOST;Database=TEST_DATABASE;Integrated Security=True;Encrypt=True'
$env:PSS_BAR_TEST_ORACLE = 'Data Source=TEST_HOST:1521/TEST_SERVICE;User Id=TEST_USER;Password=TEST_PASSWORD'
dotnet run --project BarChip.Data.Tests/BarChip.Data.Tests.csproj
```


## 源码与项目导航

公共接口和配置位于 [BarChip.Data.Abstractions](../BarChip.Data.Abstractions/README.md)。本项目的 DatabaseServiceFactory 管理连接服务生命周期，DatabaseSession 管理会话，EntityMetadata 与 QueryGuard 约束实体和表达式，NativeMapping 处理各数据库映射。契约测试见 [BarChip.Data.Tests](../BarChip.Data.Tests/README.md)，结果快照及业务持久化边界见 [综合技术说明](../PROJECT_GUIDE.md)。
