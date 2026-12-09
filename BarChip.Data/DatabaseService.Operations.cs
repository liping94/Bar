using System.Linq.Expressions;
using BarChip.Data.Abstractions;

namespace BarChip.Data;

internal abstract partial class DatabaseService
{
    /// <summary>
    /// 创建实体对应的表、集合和必要索引。
    /// </summary>
    /// <param name="createIfMissing">不存在时是否创建。</param>
    public void EnsureEntity<T>(bool createIfMissing = true) where T : class, new()
        => Execute(session => { session.EnsureEntity<T>(createIfMissing); return true; });

    /// <summary>
    /// 异步创建实体对应的表、集合和必要索引。
    /// </summary>
    /// <param name="createIfMissing">不存在时是否创建。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public Task EnsureEntityAsync<T>(bool createIfMissing = true, CancellationToken cancellationToken = default) where T : class, new()
        => ExecuteAsync(session => { session.EnsureEntity<T>(createIfMissing); return true; },
            cancellationToken: cancellationToken);

    /// <summary>
    /// 按主键读取实体。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>匹配的目标对象；不存在时为 null。</returns>
    public T? GetById<T>(object id) where T : class, new()
        => WithRepository<T, T?>(repository => repository.GetById(id));
    /// <summary>
    /// 异步按主键读取实体。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回匹配的目标对象；不存在时为 null。</returns>
    public Task<T?> GetByIdAsync<T>(object id, CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, T?>(repository => repository.GetById(id), cancellationToken);

    /// <summary>
    /// 插入一条实体记录。
    /// </summary>
    /// <param name="entity">数据实体。</param>
    public void Insert<T>(T entity) where T : class, new()
        => WithRepository<T, bool>(repository => { repository.Insert(entity); return true; });
    /// <summary>
    /// 异步插入一条实体记录。
    /// </summary>
    /// <param name="entity">数据实体。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public Task InsertAsync<T>(T entity, CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, bool>(repository => { repository.Insert(entity); return true; }, cancellationToken);

    /// <summary>
    /// 批量插入实体记录。
    /// </summary>
    /// <param name="entities">待处理的实体集合。</param>
    public void InsertMany<T>(IEnumerable<T> entities) where T : class, new()
        => WithRepository<T, bool>(repository => { repository.InsertMany(entities); return true; });
    /// <summary>
    /// 异步批量插入实体记录。
    /// </summary>
    /// <param name="entities">待处理的实体集合。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public Task InsertManyAsync<T>(IEnumerable<T> entities, CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, bool>(repository => { repository.InsertMany(entities); return true; }, cancellationToken);

    /// <summary>
    /// 按实体主键更新一条数据库记录。
    /// </summary>
    /// <param name="entity">数据实体。</param>
    /// <returns>找到目标记录并更新成功时为 true，否则为 false。</returns>
    public bool Update<T>(T entity) where T : class, new()
        => WithRepository<T, bool>(repository => repository.Update(entity));
    /// <summary>
    /// 异步按实体主键更新一条数据库记录。
    /// </summary>
    /// <param name="entity">数据实体。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回目标记录是否更新成功。</returns>
    public Task<bool> UpdateAsync<T>(T entity, CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, bool>(repository => repository.Update(entity), cancellationToken);

    /// <summary>
    /// 更新满足筛选条件的实体字段。
    /// </summary>
    /// <param name="predicate">筛选条件表达式。</param>
    /// <param name="fields">字段集合。</param>
    /// <returns>本次更新影响的记录数量。</returns>
    public int UpdateWhere<T>(Expression<Func<T, bool>> predicate, Expression<Func<T, T>> fields) where T : class, new()
        => WithRepository<T, int>(repository => repository.UpdateWhere(predicate, fields));
    /// <summary>
    /// 异步更新满足筛选条件的实体字段。
    /// </summary>
    /// <param name="predicate">筛选条件表达式。</param>
    /// <param name="fields">字段集合。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回本次更新影响的记录数量。</returns>
    public Task<int> UpdateWhereAsync<T>(Expression<Func<T, bool>> predicate, Expression<Func<T, T>> fields,
        CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, int>(repository => repository.UpdateWhere(predicate, fields), cancellationToken);

    /// <summary>
    /// 按主键删除一条实体记录。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>目标记录存在并删除成功时为 true，否则为 false。</returns>
    public bool Delete<T>(object id) where T : class, new()
        => WithRepository<T, bool>(repository => repository.Delete(id));
    /// <summary>
    /// 异步按主键删除一条实体记录。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回目标记录是否删除成功。</returns>
    public Task<bool> DeleteAsync<T>(object id, CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, bool>(repository => repository.Delete(id), cancellationToken);

    /// <summary>
    /// 删除满足筛选条件的实体记录。
    /// </summary>
    /// <param name="predicate">筛选条件表达式。</param>
    /// <returns>本次删除影响的记录数量。</returns>
    public int DeleteWhere<T>(Expression<Func<T, bool>> predicate) where T : class, new()
        => WithRepository<T, int>(repository => repository.DeleteWhere(predicate));
    /// <summary>
    /// 异步删除满足筛选条件的实体记录。
    /// </summary>
    /// <param name="predicate">筛选条件表达式。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回本次删除影响的记录数量。</returns>
    public Task<int> DeleteWhereAsync<T>(Expression<Func<T, bool>> predicate,
        CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, int>(repository => repository.DeleteWhere(predicate), cancellationToken);

    /// <summary>
    /// 统计满足筛选条件的记录数。
    /// </summary>
    /// <param name="predicate">筛选条件表达式。</param>
    /// <returns>满足筛选条件的记录数量。</returns>
    public long Count<T>(Expression<Func<T, bool>>? predicate = null) where T : class, new()
        => WithRepository<T, long>(repository => repository.Count(predicate));
    /// <summary>
    /// 异步统计满足筛选条件的记录数。
    /// </summary>
    /// <param name="predicate">筛选条件表达式。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回满足筛选条件的记录数量。</returns>
    public Task<long> CountAsync<T>(Expression<Func<T, bool>>? predicate = null, CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, long>(repository => repository.Count(predicate), cancellationToken);

    /// <summary>
    /// 发送查询并返回匹配的结果。
    /// </summary>
    /// <param name="query">查询条件。</param>
    /// <returns>满足筛选、排序和分页要求的实体集合。</returns>
    public IReadOnlyList<T> Query<T>(QuerySpec<T>? query = null) where T : class, new()
        => WithRepository<T, IReadOnlyList<T>>(repository => repository.Query(query));
    /// <summary>
    /// 异步读取满足筛选、排序和分页条件的实体。
    /// </summary>
    /// <param name="query">查询条件。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回满足筛选和排序条件的实体集合。</returns>
    public Task<IReadOnlyList<T>> QueryAsync<T>(QuerySpec<T>? query = null, CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, IReadOnlyList<T>>(repository => repository.Query(query), cancellationToken);

    /// <summary>
    /// 分批读取匹配记录并交给回调处理。
    /// </summary>
    /// <param name="query">查询条件。</param>
    /// <param name="visitor">逐条处理实体的回调。</param>
    public void Visit<T>(QuerySpec<T> query, Action<T> visitor) where T : class, new()
        => WithRepository<T, bool>(repository => { repository.Visit(query, visitor); return true; });
    /// <summary>
    /// 异步分批读取匹配记录并交给回调处理。
    /// </summary>
    /// <param name="query">查询条件。</param>
    /// <param name="visitor">逐条处理实体的回调。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public Task VisitAsync<T>(QuerySpec<T> query, Action<T> visitor, CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, bool>(repository => { repository.Visit(query, visitor); return true; }, cancellationToken);

    /// <summary>
    /// 在受控会话中执行实体仓储操作。
    /// </summary>
    /// <param name="action">流程动作。</param>
    /// <returns>传入回调的执行结果。</returns>
    private TResult WithRepository<T, TResult>(Func<ISessionRepository<T>, TResult> action) where T : class, new()
        => Execute(session => action(session.GetRepository<T>()));

    /// <summary>
    /// 在受控会话中异步执行实体仓储操作。
    /// </summary>
    /// <param name="action">流程动作。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回传入回调的执行结果。</returns>
    private Task<TResult> WithRepositoryAsync<T, TResult>(Func<ISessionRepository<T>, TResult> action,
        CancellationToken cancellationToken) where T : class, new()
        => ExecuteAsync(session => action(session.GetRepository<T>()),
            cancellationToken: cancellationToken);
}
