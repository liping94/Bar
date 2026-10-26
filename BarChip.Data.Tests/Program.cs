using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using BarChip.Common.Models;
using BarChip.Data;
using BarChip.Data.Abstractions;

namespace BarChip.Data.Tests;

internal static partial class Program
{
    private static int Main()
    {
        var folder = Path.Combine(Path.GetTempPath(), "bar-data-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var failures = 0;
        try
        {
            Run("配置及命名连接隔离", () => Configuration(folder));
            Run("工厂枚举选择、固定连接及生命周期", () => FactoryContract(folder));
            foreach (var provider in new[] { DatabaseProvider.SQLite, DatabaseProvider.LiteDB })
            {
                Run(provider + " 泛型实体、JSON、查询、事务、生命周期", () => Contract(provider, Local(provider, Path.Combine(folder, provider + ".db"))));
                Run(provider + " 单一服务泛型方法同步/异步契约", () => DataServiceContract(provider, folder).GetAwaiter().GetResult());
            }
            foreach (var (provider, variable) in new[] { (DatabaseProvider.SqlServer, "PSS_BAR_TEST_SQLSERVER"), (DatabaseProvider.Oracle, "PSS_BAR_TEST_ORACLE") })
            {
                var connection = Environment.GetEnvironmentVariable(variable);
                if (string.IsNullOrWhiteSpace(connection)) Console.WriteLine($"[SKIP] {provider}：未提供 {variable} 专用测试库，未验证服务器。");
                else Run(provider + " 同一存储契约", () => Contract(provider, connection));
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(folder, true);
        }
        return failures == 0 ? 0 : 1;

        void Run(string name, Action test)
        {
            try { test(); Console.WriteLine("[PASS] " + name); }
            catch (Exception ex) { failures++; Console.WriteLine("[FAIL] " + name + "\n" + ex); }
        }
    }

    private static string Local(DatabaseProvider provider, string path) => provider == DatabaseProvider.LiteDB ? "Filename=" + path : "Data Source=" + path;
    private static DatabaseOptions Options(DatabaseProvider provider, string connection) => new()
    {
        Connections = new() { ["test"] = new() { Provider = provider, ConnectionString = connection } }
    };

    private static void Contract(DatabaseProvider provider, string connection)
    {
        var options = Options(provider, connection);
        var tag = Guid.NewGuid().ToString("N");
        var ids = new List<Guid>();
        var resultIds = new List<Guid>();
        using var factory = new DatabaseServiceFactory(options);
        var database = factory.Create(provider);
        database.CheckConnectionAsync().GetAwaiter().GetResult();
        database.Execute(session => { session.EnsureEntity<ContractEntity>(); session.EnsureEntity<ResultItem>(); return true; });
        try
        {
            var first = new ContractEntity { Id = Guid.NewGuid(), RunTag = tag, Name = tag + "-first", Number = 1,
                Optional = null, Enabled = true, Status = ContractStatus.Ready, Timestamp = DateTime.UtcNow.Date,
                OffsetTime = new DateTimeOffset(2026, 10, 26, 12, 30, 0, TimeSpan.FromHours(8)),
                Payload = new() { ["中文"] = new[] { 1.5m, -2m } }, Selected = true };
            var second = new ContractEntity { Id = Guid.NewGuid(), RunTag = tag, Name = tag + "-second", Number = 2, Optional = 3,
                OffsetTime = first.OffsetTime.AddMinutes(1) };
            ids.AddRange(new[] { first.Id, second.Id });
            database.Execute(session => { session.GetRepository<ContractEntity>().InsertMany(new[] { first, second }); return true; });
            database.Execute(session =>
            {
                session.EnsureEntity<ContractEntity>(false);
                var repository = session.GetRepository<ContractEntity>();
                var read = repository.GetById(first.Id)!;
                Assert(read.Name == first.Name && read.Payload!["中文"].SequenceEqual(new[] { 1.5m, -2m }) && !read.Selected, "字段映射/JSON/NotMapped 错误。");
                Assert(read.Enabled && read.Status == ContractStatus.Ready && read.Timestamp.ToUniversalTime() == first.Timestamp
                    && read.OffsetTime.ToUniversalTime() == first.OffsetTime.ToUniversalTime(),
                    $"普通字段或时间映射错误：Enabled={read.Enabled}; Status={read.Status}; Time={read.Timestamp:O}/{first.Timestamp:O}; Offset={read.OffsetTime:O}/{first.OffsetTime:O}");
                Assert(repository.Count(e => e.RunTag == tag && e.Optional == null) == 1, "NULL 查询错误。");
                var firstName = first.Name;
                Assert(repository.Count(e => e.Name == firstName) == 1, "Column 别名查询错误。");
                Assert(repository.Count(e => e.RunTag == tag && e.Optional.HasValue && e.Optional.Value >= 3) == 1, "可空字段条件错误。");
                var day = first.Timestamp;
                var instant = first.OffsetTime;
                Assert(repository.Count(e => e.RunTag == tag && e.Timestamp >= day) == 2, "UTC 日期条件转换错误。");
                Assert(repository.Count(e => e.RunTag == tag && e.OffsetTime == instant) == 1, "带时区时间条件转换错误。");
                var selected = new[] { first.Id };
                Assert(repository.Count(e => selected.Contains(e.Id)) == 1, "集合 Contains 错误。");
                Assert(repository.Query(new() { Predicate = e => e.RunTag == tag, OrderBy = e => e.Number, Descending = true, Limit = 1 }).Single().Id == second.Id, "排序分页错误。");
                Assert(repository.Query(new() { Predicate = e => e.RunTag == tag, OrderBy = e => e.Number, Offset = 1, Limit = 1 }).Single().Id == second.Id, "跳过分页错误。");
                Assert(repository.Query(new() { Limit = 0 }).Count == 0, "零条查询错误。");
                Throws<UnsupportedQueryException>(() => repository.Count(e => e.Name.StartsWith(tag)));
                Throws<UnsupportedQueryException>(() => repository.Count(e => e.Payload!.Count > 0));
                Throws<DatabaseConfigurationException>(() => repository.GetById("wrong-key-type"));
                Assert(repository.UpdateWhere(e => e.Id == first.Id, e => new ContractEntity { Number = 7 }) == 1, "条件更新错误。");
                Assert(repository.GetById(first.Id)!.Name == first.Name && repository.GetById(first.Id)!.Number == 7, "条件更新覆盖其它字段。");
                read.Number = 9; read.Payload = new() { ["空数组"] = Array.Empty<decimal>() };
                Assert(repository.Update(read), "实体更新失败。");
                Assert(repository.GetById(first.Id)!.Payload!["空数组"].Length == 0, "JSON 更新错误。");
                return true;
            });
            Throws<DuplicateKeyException>(() => database.Execute(s => { s.GetRepository<ContractEntity>().Insert(first); return true; }));
            var conflicting = new ContractEntity { Id = Guid.NewGuid(), RunTag = tag, Name = first.Name }; ids.Add(conflicting.Id);
            Throws<DuplicateKeyException>(() => database.Execute(s => { s.GetRepository<ContractEntity>().Insert(conflicting); return true; }));
            Throws<ValidationException>(() => database.Execute(s =>
            { s.GetRepository<ContractEntity>().Insert(new() { Id = Guid.NewGuid(), Name = "" }); return true; }));
            var rollback = new ContractEntity { Id = Guid.NewGuid(), RunTag = tag, Name = tag + "-rollback" }; ids.Add(rollback.Id);
            Throws<InvalidOperationException>(() => database.Execute<bool>(s =>
            { s.GetRepository<ContractEntity>().Insert(rollback); throw new InvalidOperationException("rollback"); }, true));
            Assert(database.Execute(s => s.GetRepository<ContractEntity>().GetById(rollback.Id)) is null, "事务未回滚。");
            var batch = Enumerable.Range(0, 202).Select(i => new ContractEntity { Id = Guid.NewGuid(), RunTag = tag, Name = tag + "-batch-" + i }).ToArray();
            ids.AddRange(batch.Select(x => x.Id)); batch[^1].Id = batch[0].Id;
            Throws<DuplicateKeyException>(() => database.Execute(s => { s.GetRepository<ContractEntity>().InsertMany(batch); return true; }));
            Assert(database.Execute(s => s.GetRepository<ContractEntity>().Count(e => e.RunTag == tag)) == 2, "批量失败留下部分数据。");
            Throws<InvalidOperationException>(() => database.Execute(s =>
            {
                try { s.GetRepository<ContractEntity>().InsertMany(batch); } catch { }
                return true;
            }, true));
            Assert(database.Execute(s => s.GetRepository<ContractEntity>().Count(e => e.RunTag == tag)) == 2,
                "吞掉批量异常后不应提交部分事务。");

            var result = new ResultItem { Ith = 12.3, Iop = 15.2, Pout = 30, Vop = 2.4, PeakWavelength = 980,
                SlopeEfficiency = 0.8, SpectralWidth = 1.2, SeriesResistance = 3,
                OsaPoints = new[] { new OsaPoint { PointId = Guid.NewGuid(), CenterWavelength = 980.1, PeakPower = -12.5 } } };
            var snapshot = result.Snapshot(); resultIds.Add(result.Id);
            database.Execute(s => { s.GetRepository<ResultItem>().Insert(snapshot); return true; });
            result.OsaPoints[0].CenterWavelength = 1;
            var restored = database.Execute(s => s.GetRepository<ResultItem>().GetById(result.Id))!;
            Assert(restored.Ith == 12.3 && restored.OsaPoints[0].CenterWavelength == 980.1 && restored.Id == snapshot.Id, "ResultItem 完整快照还原失败。");
            restored.OsaPoints = Array.Empty<OsaPoint>();
            database.Execute(s => s.GetRepository<ResultItem>().Update(restored));
            Assert(database.Execute(s => s.GetRepository<ResultItem>().GetById(result.Id))!.OsaPoints.Length == 0, "空光谱集合还原失败。");

            var escaped = database.Execute(s => s.GetRepository<ResultItem>());
            Throws<ObjectDisposedException>(() => escaped.Count());
            database.Execute(s =>
            {
                Throws<InvalidOperationException>(() => Task.Run(() => s.GetRepository<ResultItem>().Count()).GetAwaiter().GetResult());
                Throws<InvalidOperationException>(() => database.Execute(_ => true));
                Throws<InvalidOperationException>(() => database.ExecuteAsync(_ => true));
                return true;
            });
            Throws<ArgumentException>(() => database.Execute(async s => { await Task.Yield(); return 1; }));
            Task.WhenAll(Enumerable.Range(0, 8).Select(_ => database.ExecuteAsync(s => s.GetRepository<ResultItem>().Count()))).GetAwaiter().GetResult();
            database.Dispose();
            using var reopenedFactory = new DatabaseServiceFactory(options);
            var reopened = reopenedFactory.Create(provider);
            Assert(reopened.Execute(s => s.GetRepository<ResultItem>().GetById(result.Id))!.Ith == result.Ith, "重启后数据丢失。");
        }
        finally
        {
            database.Dispose();
            using var cleanupFactory = new DatabaseServiceFactory(options);
            var cleanup = cleanupFactory.Create(provider);
            cleanup.Execute(s =>
            {
                var entityRepo = s.GetRepository<ContractEntity>();
                foreach (var id in ids.Distinct()) entityRepo.Delete(id);
                var results = s.GetRepository<ResultItem>();
                foreach (var id in resultIds) results.Delete(id);
                return true;
            }, true);
        }
    }

    private static void Configuration(string folder)
    {
        var config = Path.Combine(folder, "database.json");
        File.WriteAllText(config, "{\"Database\":{\"DefaultConnection\":\"one\",\"Connections\":{\"one\":{\"Provider\":\"SQLite\",\"ConnectionString\":\"Data Source=one.db\"},\"two\":{\"Provider\":\"LiteDB\",\"ConnectionString\":\"Filename=two.db\"}}}}");
        using (var factory = new DatabaseServiceFactory(DatabaseConfiguration.Load(config), folder))
        {
            var record = new ResultItem { Ith = 1 };
            factory.Create(DatabaseProvider.SQLite).Execute(s => { s.EnsureEntity<ResultItem>(); s.GetRepository<ResultItem>().Insert(record); return true; });
            Assert(factory.Create(DatabaseProvider.LiteDB).Execute(s => { s.EnsureEntity<ResultItem>(); return s.GetRepository<ResultItem>().Count(); }) == 0, "命名连接串库。");
            Throws<DatabaseConfigurationException>(() => factory.Create(DatabaseProvider.SQLite, "missing"));
            foreach (var name in new[] { "one", "two" })
                factory.Create(name == "one" ? DatabaseProvider.SQLite : DatabaseProvider.LiteDB).Execute(s =>
                {
                    Throws<DatabaseConfigurationException>(() => s.EnsureEntity<AlternateKeyEntity>(false));
                    s.EnsureEntity<AlternateKeyEntity>();
                    var repo = s.GetRepository<AlternateKeyEntity>();
                    repo.Insert(new AlternateKeyEntity { Code = "actual-key", Id = "ordinary-property", Data = new byte[] { 1, 3, 5 } });
                    var saved = repo.GetById("actual-key")!;
                    Assert(saved.Id == "ordinary-property" && saved.Data.SequenceEqual(new byte[] { 1, 3, 5 }),
                        $"{name} 非 Id 主键或二进制字段错误：Id={saved.Id}，Data={Convert.ToHexString(saved.Data)}。");
                    Assert(repo.Delete("actual-key") && !repo.Delete("missing"), "非 Id 主键删除错误。");
                    return true;
                });
        }
        var variable = "PSS_BAR_Database__Connections__one__ConnectionString";
        var previous = Environment.GetEnvironmentVariable(variable);
        try
        {
            Environment.SetEnvironmentVariable(variable, "Data Source=override.db");
            Assert(DatabaseConfiguration.Load(config).Connections["one"].ConnectionString.EndsWith("override.db"), "环境变量未覆盖配置。");
        }
        finally { Environment.SetEnvironmentVariable(variable, previous); }
        Assert(DatabaseConfiguration.Load(Path.Combine(folder, "missing.json")).Connections.ContainsKey("LocalSqlite"), "默认配置错误。");
        File.WriteAllText(config, "{broken"); Throws<DatabaseConfigurationException>(() => DatabaseConfiguration.Load(config));
        File.WriteAllText(config, "{\"Database\":{\"Connections\":{\"one\":{\"Provider\":\"NotADatabase\",\"ConnectionString\":\"secret\"}}}}");
        Throws<DatabaseConfigurationException>(() => DatabaseConfiguration.Load(config));
    }

    private static void Assert(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }
}

public enum ContractStatus { Unknown, Ready }

[Table("BarDataContractTests")]
public sealed class ContractEntity
{
    [Key] public Guid Id { get; set; }
    [MaxLength(40), DatabaseIndex] public string RunTag { get; set; } = "";
    [Required, MaxLength(100), Column("DisplayName"), DatabaseIndex(Unique = true)] public string Name { get; set; } = "";
    public int Number { get; set; }
    public int? Optional { get; set; }
    public bool Enabled { get; set; }
    public ContractStatus Status { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow.Date;
    public DateTimeOffset OffsetTime { get; set; } = DateTimeOffset.UtcNow;
    [JsonColumn] public Dictionary<string, decimal[]>? Payload { get; set; }
    [NotMapped] public bool Selected { get; set; }
}

[Table("BarDataAlternateKeyTests")]
public sealed class AlternateKeyEntity
{
    [Key, MaxLength(100), Column("RecordKey")] public string Code { get; set; } = "";
    public string Id { get; set; } = "";
    public byte[] Data { get; set; } = Array.Empty<byte>();
}
