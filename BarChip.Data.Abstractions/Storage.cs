using System.Linq.Expressions;

namespace BarChip.Data.Abstractions;

/// <summary>
/// 将复杂属性保存为单个 JSON 值，查询不展开其内部成员。
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class JsonColumnAttribute : Attribute { }

/// <summary>原样保存长文本，不再次进行 JSON 编码，不适用于主键和索引。</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class TextColumnAttribute : Attribute { }

[AttributeUsage(AttributeTargets.Property)]
public sealed class DatabaseIndexAttribute : Attribute
{
    /// <summary>
    /// 是否要求唯一值。
    /// </summary>
    public bool Unique { get; set; }
}

public sealed class QuerySpec<T>
{
    /// <summary>
    /// 筛选条件表达式。
    /// </summary>
    public Expression<Func<T, bool>>? Predicate { get; init; }
    /// <summary>
    /// 排序字段表达式。
    /// </summary>
    public Expression<Func<T, object>>? OrderBy { get; init; }
    /// <summary>
    /// 是否按降序排列。
    /// </summary>
    public bool Descending { get; init; }
    /// <summary>
    /// 跳过的记录数。
    /// </summary>
    public int Offset { get; init; }
    /// <summary>
    /// 最多读取的记录数。
    /// </summary>
    public int? Limit { get; init; }

    /// <summary>可选的只读字段投影，使用 x => new T { Property = x.Property }。</summary>
    public Expression<Func<T, T>>? SelectFields { get; init; }
}

/// <summary>
/// 在会话回调内使用的同步实体仓储。
/// </summary>
public interface ISessionRepository<T> where T : class, new()
{
    /// <summary>
    /// 按主键读取实体。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>匹配的目标对象；不存在时为 null。</returns>
    T? GetById(object id);
    /// <summary>
    /// 插入一条实体记录。
    /// </summary>
    /// <param name="entity">数据实体。</param>
    void Insert(T entity);
    /// <summary>
    /// 批量插入实体记录。
    /// </summary>
    /// <param name="entities">待处理的实体集合。</param>
    void InsertMany(IEnumerable<T> entities);
    /// <summary>
    /// 按实体主键更新一条数据库记录。
    /// </summary>
    /// <param name="entity">数据实体。</param>
    /// <returns>找到目标记录并更新成功时为 true，否则为 false。</returns>
    bool Update(T entity);
    /// <summary>
    /// 更新满足筛选条件的实体字段。
    /// </summary>
    /// <param name="predicate">筛选条件表达式。</param>
    /// <param name="fields">字段集合。</param>
    /// <returns>本次更新影响的记录数量。</returns>
    int UpdateWhere(Expression<Func<T, bool>> predicate, Expression<Func<T, T>> fields);
    /// <summary>
    /// 按主键删除一条实体记录。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>目标记录存在并删除成功时为 true，否则为 false。</returns>
    bool Delete(object id);
    /// <summary>
    /// 删除满足筛选条件的实体记录。
    /// </summary>
    /// <param name="predicate">筛选条件表达式。</param>
    /// <returns>本次删除影响的记录数量。</returns>
    int DeleteWhere(Expression<Func<T, bool>> predicate);
    /// <summary>
    /// 统计满足筛选条件的记录数。
    /// </summary>
    /// <param name="predicate">筛选条件表达式。</param>
    /// <returns>满足筛选条件的记录数量。</returns>
    long Count(Expression<Func<T, bool>>? predicate = null);
    /// <summary>
    /// 发送查询并返回匹配的结果。
    /// </summary>
    /// <param name="query">查询条件。</param>
    /// <returns>满足筛选、排序和分页要求的实体集合。</returns>
    IReadOnlyList<T> Query(QuerySpec<T>? query = null);
    /// <summary>
    /// 分批读取匹配记录并交给回调处理。
    /// </summary>
    /// <param name="query">查询条件。</param>
    /// <param name="visitor">逐条处理实体的回调。</param>
    void Visit(QuerySpec<T> query, Action<T> visitor);
}

/// <summary>
/// 由工厂创建的固定数据库连接服务，通过泛型方法访问实体。
/// </summary>
public interface IDataService : IDisposable
{
    /// <summary>
    /// 数据库类型。
    /// </summary>
    DatabaseProvider Provider { get; }
    /// <summary>
    /// 连接名称。
    /// </summary>
    string ConnectionName { get; }
    /// <summary>
    /// 检查通信连接。
    /// </summary>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    Task CheckConnectionAsync(CancellationToken cancellationToken = default);
    /// <summary>
    /// 执行当前操作。
    /// </summary>
    /// <param name="action">流程动作。</param>
    /// <param name="transaction">是否启用数据库事务。</param>
    /// <returns>传入回调的执行结果。</returns>
    TResult Execute<TResult>(Func<IDatabaseSession, TResult> action, bool transaction = false);
    /// <summary>
    /// 异步执行当前操作。
    /// </summary>
    /// <param name="action">流程动作。</param>
    /// <param name="transaction">是否启用数据库事务。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回传入回调的执行结果。</returns>
    Task<TResult> ExecuteAsync<TResult>(Func<IDatabaseSession, TResult> action,
        bool transaction = false, CancellationToken cancellationToken = default);
    /// <summary>
    /// 创建实体对应的表、集合和必要索引。
    /// </summary>
    /// <param name="createIfMissing">不存在时是否创建。</param>
    void EnsureEntity<T>(bool createIfMissing = true) where T : class, new();
    /// <summary>
    /// 异步创建实体对应的表、集合和必要索引。
    /// </summary>
    /// <param name="createIfMissing">不存在时是否创建。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    Task EnsureEntityAsync<T>(bool createIfMissing = true, CancellationToken cancellationToken = default) where T : class, new();
    /// <summary>
    /// 按与实体主键类型一致的标识读取记录。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>匹配的目标对象；不存在时为 null。</returns>
    T? GetById<T>(object id) where T : class, new();
    /// <summary>
    /// 异步按主键读取实体。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回匹配的目标对象；不存在时为 null。</returns>
    Task<T?> GetByIdAsync<T>(object id, CancellationToken cancellationToken = default) where T : class, new();
    /// <summary>
    /// 插入一条实体记录。
    /// </summary>
    /// <param name="entity">数据实体。</param>
    void Insert<T>(T entity) where T : class, new();
    /// <summary>
    /// 异步插入一条实体记录。
    /// </summary>
    /// <param name="entity">数据实体。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    Task InsertAsync<T>(T entity, CancellationToken cancellationToken = default) where T : class, new();
    /// <summary>
    /// 批量插入实体记录。
    /// </summary>
    /// <param name="entities">待处理的实体集合。</param>
    void InsertMany<T>(IEnumerable<T> entities) where T : class, new();
    /// <summary>
    /// 异步批量插入实体记录。
    /// </summary>
    /// <param name="entities">待处理的实体集合。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    Task InsertManyAsync<T>(IEnumerable<T> entities, CancellationToken cancellationToken = default) where T : class, new();
    /// <summary>
    /// 按实体主键更新一条数据库记录。
    /// </summary>
    /// <param name="entity">数据实体。</param>
    /// <returns>找到目标记录并更新成功时为 true，否则为 false。</returns>
    bool Update<T>(T entity) where T : class, new();
    /// <summary>
    /// 异步按实体主键更新一条数据库记录。
    /// </summary>
    /// <param name="entity">数据实体。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回目标记录是否更新成功。</returns>
    Task<bool> UpdateAsync<T>(T entity, CancellationToken cancellationToken = default) where T : class, new();
    /// <summary>
    /// 更新满足筛选条件的实体字段。
    /// </summary>
    /// <param name="predicate">筛选条件表达式。</param>
    /// <param name="fields">字段集合。</param>
    /// <returns>本次更新影响的记录数量。</returns>
    int UpdateWhere<T>(Expression<Func<T, bool>> predicate, Expression<Func<T, T>> fields) where T : class, new();
    /// <summary>
    /// 异步更新满足筛选条件的实体字段。
    /// </summary>
    /// <param name="predicate">筛选条件表达式。</param>
    /// <param name="fields">字段集合。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回本次更新影响的记录数量。</returns>
    Task<int> UpdateWhereAsync<T>(Expression<Func<T, bool>> predicate, Expression<Func<T, T>> fields,
        CancellationToken cancellationToken = default) where T : class, new();
    /// <summary>
    /// 按主键删除一条实体记录。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>目标记录存在并删除成功时为 true，否则为 false。</returns>
    bool Delete<T>(object id) where T : class, new();
    /// <summary>
    /// 异步按主键删除一条实体记录。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回目标记录是否删除成功。</returns>
    Task<bool> DeleteAsync<T>(object id, CancellationToken cancellationToken = default) where T : class, new();
    /// <summary>
    /// 删除满足筛选条件的实体记录。
    /// </summary>
    /// <param name="predicate">筛选条件表达式。</param>
    /// <returns>本次删除影响的记录数量。</returns>
    int DeleteWhere<T>(Expression<Func<T, bool>> predicate) where T : class, new();
    /// <summary>
    /// 异步删除满足筛选条件的实体记录。
    /// </summary>
    /// <param name="predicate">筛选条件表达式。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回本次删除影响的记录数量。</returns>
    Task<int> DeleteWhereAsync<T>(Expression<Func<T, bool>> predicate,
        CancellationToken cancellationToken = default) where T : class, new();
    /// <summary>
    /// 统计满足筛选条件的记录数。
    /// </summary>
    /// <param name="predicate">筛选条件表达式。</param>
    /// <returns>满足筛选条件的记录数量。</returns>
    long Count<T>(Expression<Func<T, bool>>? predicate = null) where T : class, new();
    /// <summary>
    /// 异步统计满足筛选条件的记录数。
    /// </summary>
    /// <param name="predicate">筛选条件表达式。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回满足筛选条件的记录数量。</returns>
    Task<long> CountAsync<T>(Expression<Func<T, bool>>? predicate = null, CancellationToken cancellationToken = default) where T : class, new();
    /// <summary>
    /// 发送查询并返回匹配的结果。
    /// </summary>
    /// <param name="query">查询条件。</param>
    /// <returns>满足筛选、排序和分页要求的实体集合。</returns>
    IReadOnlyList<T> Query<T>(QuerySpec<T>? query = null) where T : class, new();
    /// <summary>
    /// 异步读取满足筛选、排序和分页条件的实体。
    /// </summary>
    /// <param name="query">查询条件。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回满足筛选和排序条件的实体集合。</returns>
    Task<IReadOnlyList<T>> QueryAsync<T>(QuerySpec<T>? query = null, CancellationToken cancellationToken = default) where T : class, new();
    /// <summary>
    /// 分批读取匹配记录并交给回调处理。
    /// </summary>
    /// <param name="query">查询条件。</param>
    /// <param name="visitor">逐条处理实体的回调。</param>
    void Visit<T>(QuerySpec<T> query, Action<T> visitor) where T : class, new();
    /// <summary>
    /// 异步分批读取匹配记录并交给回调处理。
    /// </summary>
    /// <param name="query">查询条件。</param>
    /// <param name="visitor">逐条处理实体的回调。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    Task VisitAsync<T>(QuerySpec<T> query, Action<T> visitor, CancellationToken cancellationToken = default) where T : class, new();
}

public interface IDatabaseSession
{
    /// <summary>
    /// 获取当前会话中的实体仓储。
    /// </summary>
    /// <returns>当前会话中的实体仓储。</returns>
    ISessionRepository<T> GetRepository<T>() where T : class, new();
    /// <summary>
    /// 创建实体对应的表、集合和必要索引。
    /// </summary>
    /// <param name="createIfMissing">不存在时是否创建。</param>
    void EnsureEntity<T>(bool createIfMissing = true) where T : class, new();

    /// <summary>
    /// 为已有 SQLite 表显式补充实体中的可空字符串列；LiteDB 无固定列结构，因此不执行操作。
    /// </summary>
    /// <param name="propertyName">实体属性名。</param>
    void EnsureSqliteNullableStringColumn<T>(string propertyName) where T : class, new();
}

public sealed class DatabaseConfigurationException : Exception
{
    /// <summary>
    /// 初始化 DatabaseConfigurationException 实例。
    /// </summary>
    /// <param name="message">提示或日志消息。</param>
    public DatabaseConfigurationException(string message) : base(message) { }
}

public sealed class DuplicateKeyException : Exception
{
    /// <summary>
    /// 初始化 DuplicateKeyException 实例。
    /// </summary>
    /// <param name="message">提示或日志消息。</param>
    public DuplicateKeyException(string message) : base(message) { }
}

public sealed class UnsupportedQueryException : NotSupportedException
{
    /// <summary>
    /// 初始化 UnsupportedQueryException 实例。
    /// </summary>
    /// <param name="message">提示或日志消息。</param>
    public UnsupportedQueryException(string message) : base(message) { }
}

public sealed class DatabaseOperationException : Exception
{
    /// <summary>
    /// 连接名称。
    /// </summary>
    public string ConnectionName { get; }
    /// <summary>
    /// 初始化 DatabaseOperationException 实例。
    /// </summary>
    /// <param name="connectionName">连接名称。</param>
    /// <param name="code">数据库驱动的错误类型或错误码。</param>
    public DatabaseOperationException(string connectionName, string code)
        : base($"数据库连接“{connectionName}”操作失败（{code}）。请检查连接、权限和表结构。") => ConnectionName = connectionName;
}
