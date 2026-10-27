using System.Reflection;
using System.Runtime.CompilerServices;
using BarChip.Data.Abstractions;
using LiteDB;
using Microsoft.Data.Sqlite;

namespace BarChip.Data;

/// <summary>
/// 管理单个数据库连接的生命周期和通用操作。
/// </summary>
internal abstract partial class DatabaseService : IDataService
{
    /// <summary>
    /// 数据库类型。
    /// </summary>
    public DatabaseProvider Provider => Options.Provider;
    /// <summary>
    /// 连接名称。
    /// </summary>
    public string ConnectionName { get; }
    /// <summary>
    /// 配置选项。
    /// </summary>
    protected DatabaseConnectionOptions Options { get; }
    private readonly object _gate = new();
    private readonly ReaderWriterLockSlim _lifetime = new();
    [ThreadStatic] private static HashSet<DatabaseService>? _executing;
    private bool _disposed;

    /// <summary>
    /// 初始化 DatabaseService 实例。
    /// </summary>
    /// <param name="connectionName">连接名称。</param>
    /// <param name="options">配置选项。</param>
    protected DatabaseService(string connectionName, DatabaseConnectionOptions options)
    {
        ConnectionName = connectionName;
        Options = options;
    }

    /// <summary>
    /// 是否已释放资源。
    /// </summary>
    internal bool IsDisposed
    {
        get
        {
            _lifetime.EnterReadLock();
            try { return _disposed; }
            finally { _lifetime.ExitReadLock(); }
        }
    }

    /// <summary>
    /// 阻止在数据库回调中重新调用外层服务。
    /// </summary>
    internal static void CheckOutsideCallback()
    {
        if (_executing?.Count > 0)
            throw new InvalidOperationException("不能在数据库回调中再次调用数据服务或工厂，请复用当前 session。");
    }

    /// <summary>
    /// 打开固定连接上的数据库会话。
    /// </summary>
    /// <returns>固定连接上的数据库访问会话。</returns>
    protected abstract DatabaseSession OpenSession();
    /// <summary>
    /// 提供连接释放扩展点，由具体数据库服务实现。
    /// </summary>
    protected virtual void DisposeConnection() { }

    /// <summary>
    /// 执行当前操作。
    /// </summary>
    /// <param name="action">流程动作。</param>
    /// <param name="transaction">是否启用数据库事务。</param>
    /// <returns>传入回调的执行结果。</returns>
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

    /// <summary>
    /// 异步执行当前操作。
    /// </summary>
    /// <param name="action">流程动作。</param>
    /// <param name="transaction">是否启用数据库事务。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回传入回调的执行结果。</returns>
    public Task<TResult> ExecuteAsync<TResult>(Func<IDatabaseSession, TResult> action,
        bool transaction = false, CancellationToken cancellationToken = default)
    {
        CheckOutsideCallback();
        return Task.Run(() => Execute(action, transaction), cancellationToken);
    }

    /// <summary>
    /// 检查通信连接。
    /// </summary>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public Task CheckConnectionAsync(CancellationToken cancellationToken = default)
        => ExecuteAsync(_ => true, cancellationToken: cancellationToken);

    /// <summary>
    /// 判断数据库异常是否表示唯一键冲突。
    /// </summary>
    /// <param name="ex">本次捕获的异常。</param>
    /// <returns>数据库异常是否表示唯一键冲突的判断结果。</returns>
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
    /// <summary>
    /// 判断异常是否来自底层数据库驱动。
    /// </summary>
    /// <param name="ex">本次捕获的异常。</param>
    /// <returns>异常是否来自底层数据库驱动的判断结果。</returns>
    private static bool IsDriverException(Exception ex) => ex is LiteException or System.Data.Common.DbException
        || ex.GetType().Namespace?.StartsWith("SqlSugar", StringComparison.Ordinal) == true;
    /// <summary>
    /// 将数据库异常映射为统一错误码。
    /// </summary>
    /// <param name="ex">本次捕获的异常。</param>
    /// <returns>数据库异常对应的统一错误码。</returns>
    private static string ErrorCode(Exception ex) => ex is LiteException lite ? $"LiteDB {lite.ErrorCode}"
        : ex is SqliteException sqlite ? $"SQLite {sqlite.SqliteExtendedErrorCode}"
        : ex.GetType().Name + " " + ex.GetType().GetProperty("Number")?.GetValue(ex);

    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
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
