using System.IO;
using System.ComponentModel.DataAnnotations;
using BarChip.Common.Models;
using BarChip.Data;
using BarChip.Data.Abstractions;
using Prism.DryIoc;
using Prism.Ioc;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestDataServiceInjection()
    {
        var folder = Path.Combine(Path.GetTempPath(), "bar-factory-di-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            // No default: resolving the consumer must not select a database for it.
            var options = new DatabaseOptions
            {
                Connections = new()
                {
                    ["Sqlite"] = new() { Provider = DatabaseProvider.SQLite, ConnectionString = "Data Source=sqlite.db" },
                    ["Lite"] = new() { Provider = DatabaseProvider.LiteDB, ConnectionString = "Filename=lite.db" }
                }
            };
            using var factory = new DatabaseServiceFactory(options, folder);
            var container = new DryIocContainerExtension();
            try
            {
                container.RegisterInstance<IDatabaseServiceFactory>(factory);
                container.Register<DataServiceConsumer>();
                var consumer = container.Resolve<DataServiceConsumer>();
                var injected = container.Resolve<IDatabaseServiceFactory>();
                Assert(ReferenceEquals(injected, factory), "工厂接口没有解析到注册的单例。");
                Assert(!((IContainerProvider)container).IsRegistered<IDataService>()
                    && !((IContainerProvider)container).IsRegistered<DatabaseServiceFactory>(),
                    "业务应仅注册工厂接口，由调用方选择连接。");
                Assert(!Directory.EnumerateFiles(folder).Any(), "仅注入工厂不应选择连接或创建数据库。");
                var resultId = Guid.NewGuid();
                foreach (var provider in new[] { DatabaseProvider.SQLite, DatabaseProvider.LiteDB })
                {
                    var data = injected.Create(provider);
                    data.EnsureEntityAsync<ResultItem>().GetAwaiter().GetResult();
                    data.EnsureEntityAsync<DataServiceProbe>().GetAwaiter().GetResult();
                    var value = provider == DatabaseProvider.SQLite ? 21.5 : 31.5;
                    consumer.SaveAsync(provider, new ResultItem { Id = resultId, Ith = value }).GetAwaiter().GetResult();
                    consumer.SaveAsync(provider, new DataServiceProbe { Key = 42L, Value = provider.ToString() }).GetAwaiter().GetResult();
                    Assert(data.Provider == provider && ReferenceEquals(data, injected.Create(provider, data.ConnectionName)),
                        "工厂接口选库身份或复用实例错误。");
                }
                Assert(injected.Create(DatabaseProvider.SQLite).GetById<ResultItem>(resultId)?.Ith == 21.5
                    && injected.Create(DatabaseProvider.LiteDB).GetById<ResultItem>(resultId)?.Ith == 31.5,
                    "同一个业务服务通过工厂选择不同连接时串库。");
                Assert(injected.Create(DatabaseProvider.SQLite).GetById<DataServiceProbe>(42L)?.Value == "SQLite"
                    && injected.Create(DatabaseProvider.LiteDB).GetById<DataServiceProbe>(42L)?.Value == "LiteDB",
                    "工厂接口返回的通用服务不能保存不同实体。");
            }
            finally { ((IContainerProvider)container).GetContainer().Dispose(); }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(folder, true);
        }
    }

    public sealed class DataServiceConsumer
    {
        private readonly IDatabaseServiceFactory _factory;
        public DataServiceConsumer(IDatabaseServiceFactory factory) => _factory = factory;
        public Task SaveAsync<T>(DatabaseProvider provider, T item) where T : class, new()
            => _factory.Create(provider).InsertAsync(item);
    }

    // Test fixture only: verifies that the service also handles an unrelated entity and key type.
    public sealed class DataServiceProbe
    {
        [Key] public long Key { get; set; }
        public string Value { get; set; } = "";
    }
}
