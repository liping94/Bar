using System.Linq.Expressions;

namespace BarChip.Data.Abstractions;

/// <summary>Complex properties are stored as one JSON value; their members are not queryable.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class JsonColumnAttribute : Attribute { }

[AttributeUsage(AttributeTargets.Property)]
public sealed class DatabaseIndexAttribute : Attribute
{
    public bool Unique { get; set; }
}

public sealed class QuerySpec<T>
{
    public Expression<Func<T, bool>>? Predicate { get; init; }
    public Expression<Func<T, object>>? OrderBy { get; init; }
    public bool Descending { get; init; }
    public int Offset { get; init; }
    public int? Limit { get; init; }
}

/// <summary>Synchronous operations. Repositories obtained from a session must stay inside its callback.</summary>
public interface ISessionRepository<T> where T : class, new()
{
    T? GetById(object id);
    void Insert(T entity);
    void InsertMany(IEnumerable<T> entities);
    bool Update(T entity);
    int UpdateWhere(Expression<Func<T, bool>> predicate, Expression<Func<T, T>> fields);
    bool Delete(object id);
    long Count(Expression<Func<T, bool>>? predicate = null);
    IReadOnlyList<T> Query(QuerySpec<T>? query = null);
    void Visit(QuerySpec<T> query, Action<T> visitor);
}

/// <summary>One fixed database connection, with generic methods for every entity type. Created by IDatabaseServiceFactory.</summary>
public interface IDataService : IDisposable
{
    DatabaseProvider Provider { get; }
    string ConnectionName { get; }
    Task CheckConnectionAsync(CancellationToken cancellationToken = default);
    TResult Execute<TResult>(Func<IDatabaseSession, TResult> action, bool transaction = false);
    Task<TResult> ExecuteAsync<TResult>(Func<IDatabaseSession, TResult> action,
        bool transaction = false, CancellationToken cancellationToken = default);
    void EnsureEntity<T>(bool createIfMissing = true) where T : class, new();
    Task EnsureEntityAsync<T>(bool createIfMissing = true, CancellationToken cancellationToken = default) where T : class, new();
    /// <summary>The id must have the same CLR type as the entity's [Key] property.</summary>
    T? GetById<T>(object id) where T : class, new();
    Task<T?> GetByIdAsync<T>(object id, CancellationToken cancellationToken = default) where T : class, new();
    void Insert<T>(T entity) where T : class, new();
    Task InsertAsync<T>(T entity, CancellationToken cancellationToken = default) where T : class, new();
    void InsertMany<T>(IEnumerable<T> entities) where T : class, new();
    Task InsertManyAsync<T>(IEnumerable<T> entities, CancellationToken cancellationToken = default) where T : class, new();
    bool Update<T>(T entity) where T : class, new();
    Task<bool> UpdateAsync<T>(T entity, CancellationToken cancellationToken = default) where T : class, new();
    int UpdateWhere<T>(Expression<Func<T, bool>> predicate, Expression<Func<T, T>> fields) where T : class, new();
    Task<int> UpdateWhereAsync<T>(Expression<Func<T, bool>> predicate, Expression<Func<T, T>> fields,
        CancellationToken cancellationToken = default) where T : class, new();
    bool Delete<T>(object id) where T : class, new();
    Task<bool> DeleteAsync<T>(object id, CancellationToken cancellationToken = default) where T : class, new();
    long Count<T>(Expression<Func<T, bool>>? predicate = null) where T : class, new();
    Task<long> CountAsync<T>(Expression<Func<T, bool>>? predicate = null, CancellationToken cancellationToken = default) where T : class, new();
    IReadOnlyList<T> Query<T>(QuerySpec<T>? query = null) where T : class, new();
    Task<IReadOnlyList<T>> QueryAsync<T>(QuerySpec<T>? query = null, CancellationToken cancellationToken = default) where T : class, new();
    void Visit<T>(QuerySpec<T> query, Action<T> visitor) where T : class, new();
    Task VisitAsync<T>(QuerySpec<T> query, Action<T> visitor, CancellationToken cancellationToken = default) where T : class, new();
}

public interface IDatabaseSession
{
    ISessionRepository<T> GetRepository<T>() where T : class, new();
    void EnsureEntity<T>(bool createIfMissing = true) where T : class, new();
}

public sealed class DatabaseConfigurationException : Exception
{
    public DatabaseConfigurationException(string message) : base(message) { }
}

public sealed class DuplicateKeyException : Exception
{
    public DuplicateKeyException(string message) : base(message) { }
}

public sealed class UnsupportedQueryException : NotSupportedException
{
    public UnsupportedQueryException(string message) : base(message) { }
}

public sealed class DatabaseOperationException : Exception
{
    public string ConnectionName { get; }
    public DatabaseOperationException(string connectionName, string code)
        : base($"数据库连接“{connectionName}”操作失败（{code}）。请检查连接、权限和表结构。") => ConnectionName = connectionName;
}
