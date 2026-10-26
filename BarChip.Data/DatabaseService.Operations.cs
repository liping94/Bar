using System.Linq.Expressions;
using BarChip.Data.Abstractions;

namespace BarChip.Data;

internal abstract partial class DatabaseService
{
    public void EnsureEntity<T>(bool createIfMissing = true) where T : class, new()
        => Execute(session => { session.EnsureEntity<T>(createIfMissing); return true; });

    public Task EnsureEntityAsync<T>(bool createIfMissing = true, CancellationToken cancellationToken = default) where T : class, new()
        => ExecuteAsync(session => { session.EnsureEntity<T>(createIfMissing); return true; },
            cancellationToken: cancellationToken);

    public T? GetById<T>(object id) where T : class, new()
        => WithRepository<T, T?>(repository => repository.GetById(id));
    public Task<T?> GetByIdAsync<T>(object id, CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, T?>(repository => repository.GetById(id), cancellationToken);

    public void Insert<T>(T entity) where T : class, new()
        => WithRepository<T, bool>(repository => { repository.Insert(entity); return true; });
    public Task InsertAsync<T>(T entity, CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, bool>(repository => { repository.Insert(entity); return true; }, cancellationToken);

    public void InsertMany<T>(IEnumerable<T> entities) where T : class, new()
        => WithRepository<T, bool>(repository => { repository.InsertMany(entities); return true; });
    public Task InsertManyAsync<T>(IEnumerable<T> entities, CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, bool>(repository => { repository.InsertMany(entities); return true; }, cancellationToken);

    public bool Update<T>(T entity) where T : class, new()
        => WithRepository<T, bool>(repository => repository.Update(entity));
    public Task<bool> UpdateAsync<T>(T entity, CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, bool>(repository => repository.Update(entity), cancellationToken);

    public int UpdateWhere<T>(Expression<Func<T, bool>> predicate, Expression<Func<T, T>> fields) where T : class, new()
        => WithRepository<T, int>(repository => repository.UpdateWhere(predicate, fields));
    public Task<int> UpdateWhereAsync<T>(Expression<Func<T, bool>> predicate, Expression<Func<T, T>> fields,
        CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, int>(repository => repository.UpdateWhere(predicate, fields), cancellationToken);

    public bool Delete<T>(object id) where T : class, new()
        => WithRepository<T, bool>(repository => repository.Delete(id));
    public Task<bool> DeleteAsync<T>(object id, CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, bool>(repository => repository.Delete(id), cancellationToken);

    public long Count<T>(Expression<Func<T, bool>>? predicate = null) where T : class, new()
        => WithRepository<T, long>(repository => repository.Count(predicate));
    public Task<long> CountAsync<T>(Expression<Func<T, bool>>? predicate = null, CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, long>(repository => repository.Count(predicate), cancellationToken);

    public IReadOnlyList<T> Query<T>(QuerySpec<T>? query = null) where T : class, new()
        => WithRepository<T, IReadOnlyList<T>>(repository => repository.Query(query));
    public Task<IReadOnlyList<T>> QueryAsync<T>(QuerySpec<T>? query = null, CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, IReadOnlyList<T>>(repository => repository.Query(query), cancellationToken);

    public void Visit<T>(QuerySpec<T> query, Action<T> visitor) where T : class, new()
        => WithRepository<T, bool>(repository => { repository.Visit(query, visitor); return true; });
    public Task VisitAsync<T>(QuerySpec<T> query, Action<T> visitor, CancellationToken cancellationToken = default) where T : class, new()
        => WithRepositoryAsync<T, bool>(repository => { repository.Visit(query, visitor); return true; }, cancellationToken);

    private TResult WithRepository<T, TResult>(Func<ISessionRepository<T>, TResult> action) where T : class, new()
        => Execute(session => action(session.GetRepository<T>()));

    private Task<TResult> WithRepositoryAsync<T, TResult>(Func<ISessionRepository<T>, TResult> action,
        CancellationToken cancellationToken) where T : class, new()
        => ExecuteAsync(session => action(session.GetRepository<T>()),
            cancellationToken: cancellationToken);
}
