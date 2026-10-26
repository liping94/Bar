using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using BarChip.Data.Abstractions;
using LiteDB;
using SqlSugar;

namespace BarChip.Data;

internal sealed class DatabaseSession : IDatabaseSession, IDisposable
{
    internal SqlSugarClient? Sql { get; }
    internal LiteDatabase? Lite { get; }
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private bool _active = true;
    private bool _transaction;
    private bool _abortOnly;
    public DatabaseSession(SqlSugarClient sql) => Sql = sql;
    public DatabaseSession(LiteDatabase lite) => Lite = lite;

    internal void Check()
    {
        if (!_active) throw new ObjectDisposedException(nameof(IDatabaseSession), "仓储只能在所属数据库回调内使用。");
        if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("数据库会话不能跨线程使用。");
    }

    internal TResult Atomic<TResult>(Func<TResult> action, bool enabled = true)
    {
        Check();
        if (!enabled) return action();
        if (_transaction)
        {
            try { return action(); }
            catch { _abortOnly = true; throw; }
        }
        if (Sql is not null) Sql.Ado.BeginTran();
        else if (!Lite!.BeginTrans()) throw new InvalidOperationException("LiteDB 已存在未结束的事务。");
        _transaction = true;
        _abortOnly = false;
        try
        {
            var result = action();
            if (_abortOnly) throw new InvalidOperationException("事务内的批量操作失败，本次事务必须回滚。");
            if (Sql is not null) Sql.Ado.CommitTran(); else Lite!.Commit();
            return result;
        }
        catch
        {
            try { if (Sql is not null) Sql.Ado.RollbackTran(); else Lite!.Rollback(); }
            catch { /* Preserve the original failure. */ }
            throw;
        }
        finally { _transaction = false; _abortOnly = false; }
    }

    public ISessionRepository<T> GetRepository<T>() where T : class, new()
    {
        Check();
        _ = EntityMetadata.For(typeof(T));
        if (Lite is not null) NativeMapping.ConfigureBsonEntity<T>(Lite.Mapper);
        return new Repository<T>(this);
    }

    public void EnsureEntity<T>(bool createIfMissing = true) where T : class, new()
    {
        Check();
        if (_transaction) throw new InvalidOperationException("请在业务事务之前初始化表或集合；DDL 不属于通用事务契约。");
        var metadata = EntityMetadata.For(typeof(T));
        if (Lite is not null)
        {
            NativeMapping.ConfigureBsonEntity<T>(Lite.Mapper);
            if (!Lite.CollectionExists(metadata.Table) && !createIfMissing)
                throw new DatabaseConfigurationException($"集合 {metadata.Table} 不存在。");
            var collection = Lite.GetCollection<T>(metadata.Table);
            if (!createIfMissing)
            {
                var indexes = new Dictionary<string, bool>(StringComparer.Ordinal);
                using var reader = Lite.Execute("SELECT $ FROM $indexes WHERE collection = @collection",
                    new BsonDocument { ["collection"] = metadata.Table });
                while (reader.Read()) indexes[reader.Current["name"].AsString] = reader.Current["unique"].AsBoolean;
                foreach (var property in metadata.Properties)
                    if (property.GetCustomAttribute<DatabaseIndexAttribute>() is { } required && property != metadata.Key
                        && (!indexes.TryGetValue(IndexName(metadata, property), out var unique) || unique != required.Unique))
                        throw new DatabaseConfigurationException($"集合 {metadata.Table} 缺少符合要求的索引：{property.Name}。");
                return;
            }
            // EnsureIndex("_id") is a LiteDB no-op. An empty insert creates the collection
            // and its primary index without storing a placeholder document.
            if (!Lite.CollectionExists(metadata.Table)) collection.Insert(Array.Empty<T>());
            foreach (var property in metadata.Properties)
                if (property.GetCustomAttribute<DatabaseIndexAttribute>() is { } index && property != metadata.Key)
                    collection.EnsureIndex(IndexName(metadata, property), BsonExpression.Create("$." + EntityMetadata.Column(property)), index.Unique);
            return;
        }
        if (!Sql!.DbMaintenance.IsAnyTable(metadata.Table, false))
        {
            if (!createIfMissing) throw new DatabaseConfigurationException($"表 {metadata.Table} 不存在。");
            Sql.CodeFirst.InitTables<T>();
        }
        var columns = Sql.DbMaintenance.GetColumnInfosByTableName(metadata.Table, false);
        foreach (var property in metadata.Properties)
        {
            var column = columns.SingleOrDefault(c => c.DbColumnName.Equals(EntityMetadata.Column(property), StringComparison.OrdinalIgnoreCase));
            if (column is null) throw new DatabaseConfigurationException($"表 {metadata.Table} 缺少字段 {EntityMetadata.Column(property)}，请执行显式迁移。");
            if (property == metadata.Key && !column.IsPrimarykey)
                throw new DatabaseConfigurationException($"表 {metadata.Table} 的主键与实体不一致。");
            if (property.GetCustomAttribute<DatabaseIndexAttribute>() is { } index && property != metadata.Key)
            {
                var name = IndexName(metadata, property);
                if (!Sql.DbMaintenance.IsAnyIndex(name))
                {
                    if (!createIfMissing) throw new DatabaseConfigurationException($"表 {metadata.Table} 缺少索引 {name}。");
                    Sql.DbMaintenance.CreateIndex(metadata.Table, new[] { EntityMetadata.Column(property) }, name, index.Unique);
                }
            }
        }
    }

    private static string IndexName(EntityMetadata metadata, PropertyInfo property)
        => "IX_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(metadata.Table + "." + EntityMetadata.Column(property))))[..20];

    public void Dispose()
    {
        if (!_active) return;
        Check(); _active = false;
        Sql?.Dispose(); // LiteDatabase belongs to the named connection, not the short-lived session.
    }
}

internal sealed class Repository<T>(DatabaseSession session) : ISessionRepository<T>
    where T : class, new()
{
    private readonly EntityMetadata _metadata = EntityMetadata.For(typeof(T));
    private ILiteCollection<T> Collection => session.Lite!.GetCollection<T>(_metadata.Table);
    private Expression<Func<T, bool>> ById(object id)
    {
        ArgumentNullException.ThrowIfNull(id);
        _metadata.ValidateKeyType(id.GetType());
        var p = Expression.Parameter(typeof(T), "entity");
        return Expression.Lambda<Func<T, bool>>(Expression.Equal(Expression.Property(p, _metadata.Key), Expression.Constant(id, _metadata.Key.PropertyType)), p);
    }
    private Expression<Func<T, object>> KeyOrder()
    {
        var p = Expression.Parameter(typeof(T), "entity");
        return Expression.Lambda<Func<T, object>>(Expression.Convert(Expression.Property(p, _metadata.Key), typeof(object)), p);
    }

    public T? GetById(object id)
    {
        session.Check();
        return session.Sql is not null ? session.Sql.Queryable<T>().Where(ById(id)).First() : Collection.FindOne(ById(id));
    }
    public void Insert(T entity)
    {
        session.Check(); _metadata.Validate(entity);
        if (session.Sql is not null) session.Sql.Insertable(entity).ExecuteCommand(); else Collection.Insert(entity);
    }
    public void InsertMany(IEnumerable<T> entities)
    {
        session.Check(); ArgumentNullException.ThrowIfNull(entities);
        session.Atomic(() =>
        {
            // Bounded chunks avoid retaining an entire import in memory; one transaction covers all chunks.
            foreach (var chunk in entities.Chunk(200))
            {
                foreach (var entity in chunk) _metadata.Validate(entity);
                if (session.Sql is not null) session.Sql.Insertable(chunk).ExecuteCommand(); else Collection.InsertBulk(chunk);
            }
            return true;
        });
    }
    public bool Update(T entity)
    {
        session.Check(); _metadata.Validate(entity);
        return session.Sql is not null ? session.Sql.Updateable(entity).ExecuteCommand() > 0 : Collection.Update(entity);
    }
    public int UpdateWhere(Expression<Func<T, bool>> predicate, Expression<Func<T, T>> fields)
    {
        session.Check(); QueryGuard.Predicate(predicate);
        var properties = QueryGuard.Update(fields);
        var values = fields.Compile()(new T());
        foreach (var property in properties)
        {
            Validator.ValidateProperty(property.GetValue(values), new ValidationContext(values) { MemberName = property.Name });
            _metadata.ValidateValue(property, property.GetValue(values));
        }
        if (session.Sql is not null) return session.Sql.Updateable<T>().SetColumns(fields).Where(predicate).ExecuteCommand();
        // LiteDB's expression formatter may render 15.0 as integer 15. Typed parameters
        // retain the BSON types used by Insert, including nullable doubles and UTC ticks.
        var parameters = new BsonDocument();
        var assignments = new List<string>();
        foreach (var property in properties)
        {
            var parameter = "p" + parameters.Count;
            parameters[parameter] = session.Lite!.Mapper.Serialize(property.PropertyType, property.GetValue(values));
            assignments.Add(EntityMetadata.Column(property) + ": @" + parameter);
        }
        return Collection.UpdateMany(BsonExpression.Create("{ " + string.Join(", ", assignments) + " }", parameters),
            session.Lite!.Mapper.GetExpression(predicate));
    }
    public bool Delete(object id)
    {
        session.Check();
        return session.Sql is not null ? session.Sql.Deleteable<T>().Where(ById(id)).ExecuteCommand() > 0
            : Collection.DeleteMany(ById(id)) > 0;
    }
    public long Count(Expression<Func<T, bool>>? predicate = null)
    {
        session.Check();
        if (predicate is not null) QueryGuard.Predicate(predicate);
        if (session.Sql is not null)
        {
            var query = session.Sql.Queryable<T>();
            if (predicate is not null) query = query.Where(predicate);
            return query.Count();
        }
        return predicate is null ? Collection.LongCount() : Collection.LongCount(predicate);
    }
    public IReadOnlyList<T> Query(QuerySpec<T>? query = null)
    {
        var results = new List<T>();
        Visit(query ?? new(), results.Add);
        return results;
    }
    public void Visit(QuerySpec<T> query, Action<T> visitor)
    {
        session.Check(); ArgumentNullException.ThrowIfNull(query); ArgumentNullException.ThrowIfNull(visitor);
        QueryGuard.Validate(query);
        if (query.Limit == 0) return;
        var order = query.OrderBy ?? ((query.Offset > 0 || query.Limit.HasValue) ? KeyOrder() : null);
        if (session.Sql is not null)
        {
            var native = session.Sql.Queryable<T>();
            if (query.Predicate is not null) native = native.Where(query.Predicate);
            if (order is not null) native = native.OrderBy(order, query.Descending ? OrderByType.Desc : OrderByType.Asc);
            if (query.Offset > 0) native = native.Skip(query.Offset);
            if (query.Limit is { } limit) native = native.Take(limit);
            native.ForEachDataReader(visitor);
        }
        else
        {
            var native = Collection.Query();
            if (query.Predicate is not null) native = native.Where(query.Predicate);
            if (order is not null) native = native.OrderBy(order, query.Descending ? LiteDB.Query.Descending : LiteDB.Query.Ascending);
            ILiteQueryableResult<T> result = native;
            if (query.Offset > 0) result = result.Skip(query.Offset);
            if (query.Limit is { } limit) result = result.Limit(limit);
            foreach (var entity in result.ToEnumerable()) visitor(entity);
        }
    }
}
