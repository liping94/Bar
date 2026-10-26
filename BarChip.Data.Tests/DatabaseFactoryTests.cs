using BarChip.Common.Models;
using BarChip.Data.Abstractions;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace BarChip.Data.Tests;

internal static partial class Program
{
    private static void FactoryContract(string folder)
    {
        var options = new DatabaseOptions
        {
            DefaultConnection = "sqlite",
            Connections = new()
            {
                ["sqlite"] = new() { Provider = DatabaseProvider.SQLite, ConnectionString = "Data Source=factory-sqlite.db" },
                ["lite"] = new() { Provider = DatabaseProvider.LiteDB, ConnectionString = "Filename=factory-lite.db" },
                ["server"] = new() { Provider = DatabaseProvider.SqlServer, ConnectionString = "Server=unused;Database=unused;Integrated Security=True" },
                ["oracle"] = new() { Provider = DatabaseProvider.Oracle, ConnectionString = "Data Source=unused:1521/unused;User Id=unused;Password=unused" }
            }
        };
        var config = Path.Combine(folder, "factory.json");
        File.WriteAllText(config, JsonConvert.SerializeObject(new { Database = options }, new StringEnumConverter()));
        using var factory = new DatabaseServiceFactory(DatabaseConfiguration.Load(config), folder);
        IDatabaseServiceFactory injected = factory;
        var sqlite = injected.Create(DatabaseProvider.SQLite);
        var lite = injected.Create(DatabaseProvider.LiteDB);
        Assert(sqlite.Provider == DatabaseProvider.SQLite && sqlite.ConnectionName == "sqlite"
            && lite.Provider == DatabaseProvider.LiteDB && lite.ConnectionName == "lite", "实例没有公开正确的数据库类型和连接名。");
        Assert(sqlite.GetType() != lite.GetType(), "关系库和 LiteDB 没有选择各自的服务实现。");
        Assert(factory.Create(DatabaseProvider.SqlServer).Provider == DatabaseProvider.SqlServer
            && factory.Create(DatabaseProvider.Oracle).Provider == DatabaseProvider.Oracle, "服务器枚举选择错误。");
        Assert(!File.Exists(Path.Combine(folder, "factory-sqlite.db")) && !File.Exists(Path.Combine(folder, "factory-lite.db")),
            "工厂创建实例不应自动连接或保存数据。");
        Assert(ReferenceEquals(sqlite, injected.CreateDefault()) && ReferenceEquals(lite, injected.Create(DatabaseProvider.LiteDB, "LITE")),
            "默认入口或大小写连接名没有复用实例。");
        var concurrent = Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => factory.Create(DatabaseProvider.LiteDB)))).GetAwaiter().GetResult();
        Assert(concurrent.All(service => ReferenceEquals(lite, service)), "并发 Create 重复创建了同一 LiteDB 文件的实例。");
        Throws<DatabaseConfigurationException>(() => factory.Create((DatabaseProvider)999));
        Throws<DatabaseConfigurationException>(() => factory.Create(DatabaseProvider.SQLite, "missing"));
        Throws<DatabaseConfigurationException>(() => factory.Create(DatabaseProvider.LiteDB, "sqlite"));

        var id = Guid.NewGuid();
        foreach (var data in new[] { sqlite, lite })
        {
            data.EnsureEntity<ResultItem>();
            data.EnsureEntity<AlternateKeyEntity>();
            data.Insert(new ResultItem { Id = id, Ith = data.Provider == DatabaseProvider.SQLite ? 10 : 20 });
            data.Insert(new AlternateKeyEntity { Code = "key", Id = data.ConnectionName });
        }
        Assert(sqlite.GetById<ResultItem>(id)?.Ith == 10 && lite.GetById<ResultItem>(id)?.Ith == 20,
            "相同实体和 ID 在不同工厂实例中串库。");
        Assert(sqlite.GetById<AlternateKeyEntity>("key")?.Id == "sqlite" && lite.GetById<AlternateKeyEntity>("key")?.Id == "lite",
            "实例没有将所有实体固定在自己的连接中。");
        sqlite.Execute(_ =>
        {
            Throws<InvalidOperationException>(() => factory.CreateDefault());
            Throws<InvalidOperationException>(() => factory.Dispose());
            return true;
        });
        factory.Dispose();
        Throws<ObjectDisposedException>(() => injected.Create(DatabaseProvider.SQLite));
        Throws<ObjectDisposedException>(() => injected.CreateDefault());
        Throws<ObjectDisposedException>(() => lite.Count<ResultItem>());
        using (var reopened = new DatabaseServiceFactory(options, folder))
        {
            var data = reopened.Create(DatabaseProvider.LiteDB);
            Assert(data.GetById<ResultItem>(id)?.Ith == 20, "工厂释放后重新打开丢失数据或文件锁未释放。");
            data.Dispose();
            Assert(!ReferenceEquals(data, reopened.Create(DatabaseProvider.LiteDB)), "手动释放后工厂返回了失效实例。");
        }

        var variable = "PSS_BAR_Database__DefaultConnection";
        var previous = Environment.GetEnvironmentVariable(variable);
        try
        {
            Environment.SetEnvironmentVariable(variable, "lite");
            using var overridden = new DatabaseServiceFactory(DatabaseConfiguration.Load(config), folder);
            Assert(overridden.CreateDefault().Provider == DatabaseProvider.LiteDB, "环境变量没有覆盖默认工厂入口。");
            Assert(overridden.Create(DatabaseProvider.SQLite).ConnectionName == "sqlite", "默认配置覆盖了显式枚举选择。");
        }
        finally { Environment.SetEnvironmentVariable(variable, previous); }

        using (var snapshot = new DatabaseServiceFactory(options, folder))
        {
            options.DefaultConnection = "lite";
            options.Connections["sqlite"].Provider = DatabaseProvider.LiteDB;
            Assert(snapshot.CreateDefault().Provider == DatabaseProvider.SQLite && snapshot.Create(DatabaseProvider.SQLite).ConnectionName == "sqlite",
                "外部修改 options 改变了工厂已经固定的配置。");
        }
        options.Connections["sqlite"].Provider = DatabaseProvider.SQLite;
        options.Connections["sqlite2"] = new() { Provider = DatabaseProvider.SQLite, ConnectionString = "Data Source=factory-sqlite2.db" };
        options.DefaultConnection = "sqlite";
        using (var multiple = new DatabaseServiceFactory(options, folder))
        {
            Throws<DatabaseConfigurationException>(() => multiple.Create(DatabaseProvider.SQLite));
            var second = multiple.Create(DatabaseProvider.SQLite, "sqlite2");
            second.EnsureEntity<ResultItem>();
            Assert(second.Count<ResultItem>() == 0 && multiple.CreateDefault().Count<ResultItem>() == 1,
                "同一数据库类型的不同连接未隔离。");
        }
        options.DefaultConnection = null;
        using (var noDefault = new DatabaseServiceFactory(options, folder))
        {
            Assert(noDefault.Create(DatabaseProvider.LiteDB).Provider == DatabaseProvider.LiteDB, "显式选择不应依赖默认连接。");
            Throws<DatabaseConfigurationException>(() => noDefault.CreateDefault());
        }
        options.DefaultConnection = "missing";
        Throws<DatabaseConfigurationException>(() => new DatabaseServiceFactory(options, folder));
        using var onlySqlite = new DatabaseServiceFactory(Options(DatabaseProvider.SQLite, "Data Source=only-sqlite.db"), folder);
        Throws<DatabaseConfigurationException>(() => onlySqlite.Create(DatabaseProvider.LiteDB));
    }
}
