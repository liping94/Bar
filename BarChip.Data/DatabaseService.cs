using System.Reflection;
using System.Runtime.CompilerServices;
using BarChip.Data.Abstractions;
using LiteDB;
using Microsoft.Data.Sqlite;

namespace BarChip.Data;

/// <summary>Shared lifetime and operations for a single connection. Instances are created by the factory.</summary>
internal abstract partial class DatabaseService : IDataService
{
    public DatabaseProvider Provider => Options.Provider;
    public string ConnectionName { get; }
    protected DatabaseConnectionOptions Options { get; }
    private readonly object _gate = new();
    private readonly ReaderWriterLockSlim _lifetime = new();
    [ThreadStatic] private static HashSet<DatabaseService>? _executing;
    private bool _disposed;

    protected DatabaseService(string connectionName, DatabaseConnectionOptions options)
    {
        ConnectionName = connectionName;
        Options = options;
    }

    internal bool IsDisposed
    {
        get
        {
            _lifetime.EnterReadLock();
            try { return _disposed; }
            finally { _lifetime.ExitReadLock(); }
        }
    }

    internal static void CheckOutsideCallback()
    {
        if (_executing?.Count > 0)
            throw new InvalidOperationException("不能在数据库回调中再次调用数据服务或工厂，请复用当前 session。");
    }

    protected abstract DatabaseSession OpenSession();
    protected virtual void DisposeConnection() { }

    public TResult Execute<TResult>(Func<IDatabaseSession, TResult> action, bool transaction = false)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (typeof(Task).IsAssignableFrom(typeof(TResult)) || typeof(TResult) == typeof(ValueTask)
            || typeof(TResult).IsGenericType && typeof(TResult).GetGenericTypeDefinition() == typeof(ValueTask<>)
            || action.Method.GetCustomAttribute<AsyncStateMachineAttribute>() is not null)
            throw new ArgumentException("数据库回调必须同步完成，不能返回 Task/ValueTask。", nameof(action));
        CheckOutsideCallback();
        _lifetime.EnterReadLock();
        try
        {
            if (_disposed) throw new ObjectDisposedException(nameof(IDataService));
            lock (_gate)
            {
                (_executing ??= new()).Add(this);
                try
                {
                    using var session = OpenSession();
                    return session.Atomic(() =>
                    {
                        var result = action(session);
                        if (result is Task || result is IDatabaseSession || result is System.Collections.IEnumerator)
                            throw new InvalidOperationException("不能从数据库回调返回异步任务或会话对象。");
                        return result;
                    }, transaction);
                }
                catch (Exception ex) when (IsDuplicate(ex))
                { throw new DuplicateKeyException($"连接“{ConnectionName}”违反主键或唯一索引约束。"); }
                catch (Exception ex) when (IsDriverException(ex))
                { throw new DatabaseOperationException(ConnectionName, ErrorCode(ex)); }
                finally { _executing.Remove(this); }
            }
        }
        finally { _lifetime.ExitReadLock(); }
    }

    public Task<TResult> ExecuteAsync<TResult>(Func<IDatabaseSession, TResult> action,
        bool transaction = false, CancellationToken cancellationToken = default)
    {
        CheckOutsideCallback();
        return Task.Run(() => Execute(action, transaction), cancellationToken);
    }

    public Task CheckConnectionAsync(CancellationToken cancellationToken = default)
        => ExecuteAsync(_ => true, cancellationToken: cancellationToken);

    private static bool IsDuplicate(Exception ex)
    {
        for (Exception? current = ex; current is not null; current = current.InnerException)
        {
            if (current is LiteException lite && lite.ErrorCode == 110) return true;
            if (current is SqliteException sqlite && sqlite.SqliteExtendedErrorCode is 1555 or 2067) return true;
            var number = current.GetType().GetProperty("Number")?.GetValue(current);
            if (number is int n && (current.GetType().Namespace?.StartsWith("Oracle.") == true && n == 1
                || current.GetType().Namespace == "Microsoft.Data.SqlClient" && n is 2601 or 2627)) return true;
        }
        return false;
    }
    private static bool IsDriverException(Exception ex) => ex is LiteException or System.Data.Common.DbException
        || ex.GetType().Namespace?.StartsWith("SqlSugar", StringComparison.Ordinal) == true;
    private static string ErrorCode(Exception ex) => ex is LiteException lite ? $"LiteDB {lite.ErrorCode}"
        : ex is SqliteException sqlite ? $"SQLite {sqlite.SqliteExtendedErrorCode}"
        : ex.GetType().Name + " " + ex.GetType().GetProperty("Number")?.GetValue(ex);

    public void Dispose()
    {
        CheckOutsideCallback();
        _lifetime.EnterWriteLock();
        try
        {
            if (_disposed) return;
            _disposed = true;
            DisposeConnection();
        }
        finally { _lifetime.ExitWriteLock(); }
    }
}
