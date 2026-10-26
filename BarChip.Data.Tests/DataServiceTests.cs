using BarChip.Common.Models;
using BarChip.Data.Abstractions;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace BarChip.Data.Tests;

internal static partial class Program
{
    private static async Task DataServiceContract(DatabaseProvider provider, string folder)
    {
        var path = Path.Combine(folder, "configured-" + provider + ".db");
        var options = Options(provider, Local(provider, path));
        using var factory = new DatabaseServiceFactory(options);
        IDataService results = factory.Create(provider);
        Assert(!File.Exists(path), "构造服务不能自动建库/写入。");
        Throws<DatabaseConfigurationException>(() => results.EnsureEntity<ResultItem>(false));
        await results.EnsureEntityAsync<ResultItem>();
        results.EnsureEntity<ResultItem>(false);
        Throws<DatabaseConfigurationException>(() => results.GetById<ResultItem>("wrong-key-type"));
        Throws<DatabaseConfigurationException>(() => results.Delete<ResultItem>(123));
        Throws<ArgumentNullException>(() => results.GetById<ResultItem>(null!));

        var result = new ResultItem { Ith = 12.3, OsaPoints = new[] { new OsaPoint { PointId = Guid.NewGuid(), SmSr = 35 } } };
        var snapshot = result.Snapshot();
        await results.InsertAsync(snapshot);
        result.OsaPoints[0].SmSr = 0;
        var read = await results.GetByIdAsync<ResultItem>(snapshot.Id);
        Assert(read?.Ith == 12.3 && read.OsaPoints.Single().SmSr == 35, "直接插入 ResultItem 快照未完整保存。");
        Throws<DuplicateKeyException>(() => results.Insert(snapshot));
        Throws<DuplicateKeyException>(() => results.InsertAsync(snapshot).GetAwaiter().GetResult());
        read!.Ith = 14;
        Assert(await results.UpdateAsync(read), "异步实体更新失败。");
        Assert(await results.UpdateWhereAsync<ResultItem>(e => e.Id == read.Id, e => new ResultItem { Vop = 2.4 }) == 1, "异步条件更新失败。");
        Assert(results.GetById<ResultItem>(read.Id)!.Vop == 2.4, "同步读取没有读到异步写入的数据。");
        Assert(results.UpdateWhere<ResultItem>(e => e.Id == read.Id, e => new ResultItem { Ith = 15 }) == 1, "同步条件更新失败。");
        read = results.GetById<ResultItem>(read.Id)!;
        read.Ith = 16;
        Assert(results.Update(read), "同步实体更新失败。");
        Assert(!await results.UpdateAsync(new ResultItem()), "更新不存在的记录不应自动插入。");

        var batch = new[] { new ResultItem { Ith = 2 }, new ResultItem { Ith = 3 } };
        await results.InsertManyAsync(batch);
        var query = new QuerySpec<ResultItem> { Predicate = e => e.Ith >= 2, OrderBy = e => e.Ith!, Limit = 2 };
        Assert((await results.QueryAsync<ResultItem>(query)).Select(e => e.Ith).SequenceEqual(new double?[] { 2, 3 }), "异步查询排序错误。");
        Assert(results.Query<ResultItem>(query).Count == 2, "同步查询错误。");
        Assert(await results.CountAsync<ResultItem>(e => e.Ith >= 3) == 2, "异步计数错误。");
        var visited = new List<Guid>();
        await results.VisitAsync(query, e => visited.Add(e.Id));
        results.Visit(query, e => visited.Add(e.Id));
        Assert(visited.Count == 4, "流式访问错误。");

        var failingBatch = Enumerable.Range(0, 202).Select(_ => new ResultItem()).ToArray();
        failingBatch[^1].Id = failingBatch[0].Id;
        Throws<DuplicateKeyException>(() => results.InsertManyAsync(failingBatch).GetAwaiter().GetResult());
        Assert(results.Count<ResultItem>() == 3, "统一服务批量写入失败没有回滚全部分块。");
        results.InsertMany(new[] { new ResultItem { Ith = 4 } });
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Throws<OperationCanceledException>(() => results.InsertAsync(new ResultItem(), cancelled.Token).GetAwaiter().GetResult());
        Assert(await results.CountAsync<ResultItem>() == 4, "已经取消的插入仍写入了数据。");
        Assert((await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => results.CountAsync<ResultItem>()))).All(n => n == 4),
            "单例服务不能在多个调用之间复用已释放的 session。");
        Assert(await results.DeleteAsync<ResultItem>(batch[0].Id) && results.Delete<ResultItem>(batch[1].Id), "同步/异步删除失败。");
        Assert(!await results.DeleteAsync<ResultItem>(batch[0].Id) && await results.GetByIdAsync<ResultItem>(batch[0].Id) is null, "删除后依然可读取。");

        factory.Dispose();
        Throws<ObjectDisposedException>(() => results.Count<ResultItem>());
        Throws<ObjectDisposedException>(() => results.CountAsync<ResultItem>().GetAwaiter().GetResult());
        using var reopened = new DatabaseServiceFactory(options);
        IDataService restored = reopened.Create(provider);
        Assert((await restored.GetByIdAsync<ResultItem>(snapshot.Id))?.Ith == 16 && await restored.CountAsync<ResultItem>() == 2, "重启后统一服务数据丢失。");
    }

}
