using BarChip.Data.Abstractions;
using LiteDB;
using Microsoft.Data.Sqlite;

namespace BarChip.Data;

/// <summary>
/// 按数据库类型选择服务，并将服务固定到对应的命名连接。
/// </summary>
public sealed class DatabaseServiceFactory : IDatabaseServiceFactory, IDisposable
{
    private readonly Dictionary<string, DatabaseConnectionOptions> _connections = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DatabaseService> _services = new(StringComparer.OrdinalIgnoreCase);
    private readonly string? _defaultConnection;
    private readonly object _gate = new();
    private bool _disposed;

    /// <summary>
    /// 初始化 DatabaseServiceFactory 实例。
    /// </summary>
    /// <param name="options">配置选项。</param>
    /// <param name="baseDirectory">相对路径使用的基准目录。</param>
    public DatabaseServiceFactory(DatabaseOptions options, string? baseDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        baseDirectory ??= AppContext.BaseDirectory;
        if (options.Connections is null || options.Connections.Count == 0)
            throw new DatabaseConfigurationException("至少需要一个数据库连接。");
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in options.Connections)
        {
            if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value is null || !Enum.IsDefined(typeof(DatabaseProvider), pair.Value.Provider)
                || string.IsNullOrWhiteSpace(pair.Value.ConnectionString) || pair.Value.CommandTimeoutSeconds <= 0)
                throw new DatabaseConfigurationException($"连接“{pair.Key}”配置无效。");
            try
            {
                var value = new DatabaseConnectionOptions { Provider = pair.Value.Provider,
                    ConnectionString = pair.Value.ConnectionString, CommandTimeoutSeconds = pair.Value.CommandTimeoutSeconds };
                string? file = null;
                if (value.Provider == DatabaseProvider.SQLite)
                {
                    var builder = new SqliteConnectionStringBuilder(value.ConnectionString);
                    file = NormalizePath(builder.DataSource, baseDirectory);
                    builder.DataSource = file; value.ConnectionString = builder.ToString();
                }
                else if (value.Provider == DatabaseProvider.LiteDB)
                {
                    var builder = new ConnectionString(value.ConnectionString);
                    file = NormalizePath(builder.Filename, baseDirectory);
                    var values = new System.Data.Common.DbConnectionStringBuilder { ConnectionString = value.ConnectionString };
                    values["Filename"] = file; value.ConnectionString = values.ConnectionString;
                }
                if (file is not null && !files.Add(file))
                    throw new DatabaseConfigurationException("多个连接不能指向同一个本地数据库文件，请复用同一个连接名。");
                if (!_connections.TryAdd(pair.Key, value))
                    throw new DatabaseConfigurationException("数据库连接名不能重复（不区分大小写）。");
            }
            catch (DatabaseConfigurationException) { throw; }
            catch { throw new DatabaseConfigurationException($"连接“{pair.Key}”的连接字符串或文件路径无效。"); }
        }
        if (options.DefaultConnection is not null
            && (string.IsNullOrWhiteSpace(options.DefaultConnection) || !_connections.ContainsKey(options.DefaultConnection)))
            throw new DatabaseConfigurationException("DefaultConnection 必须指向已配置的连接。");
        _defaultConnection = options.DefaultConnection ?? (_connections.Count == 1 ? _connections.Keys.Single() : null);
    }

    /// <summary>
    /// 复用指定连接的数据服务；同一数据库类型存在多个连接时需提供名称。
    /// </summary>
    /// <param name="provider">数据库类型。</param>
    /// <param name="connectionName">连接名称。</param>
    /// <returns>固定到所选数据库连接的数据服务。</returns>
    public IDataService Create(DatabaseProvider provider, string? connectionName = null)
    {
        DatabaseService.CheckOutsideCallback();
        lock (_gate)
        {
            ThrowIfDisposed();
            if (!Enum.IsDefined(typeof(DatabaseProvider), provider))
                throw new DatabaseConfigurationException("不支持的数据库类型。");
            string name;
            if (connectionName is not null)
            {
                name = _connections.Keys.SingleOrDefault(key => key.Equals(connectionName, StringComparison.OrdinalIgnoreCase))
                    ?? throw new DatabaseConfigurationException($"未找到数据库连接“{connectionName}”。");
                if (_connections[name].Provider != provider)
                    throw new DatabaseConfigurationException($"连接“{name}”是 {_connections[name].Provider}，与请求的 {provider} 不一致。");
            }
            else
            {
                var matches = _connections.Where(pair => pair.Value.Provider == provider).Select(pair => pair.Key).ToArray();
                if (matches.Length == 0) throw new DatabaseConfigurationException($"尚未配置 {provider} 连接。");
                if (matches.Length > 1)
                    throw new DatabaseConfigurationException($"配置了多个 {provider} 连接：{string.Join("、", matches)}。请在 Create 时指定连接名。");
                name = matches[0];
            }
            if (_services.TryGetValue(name, out var service) && !service.IsDisposed) return service;
            var options = _connections[name];
            service = provider switch
            {
                DatabaseProvider.LiteDB => new LiteDbDataService(name, options),
                DatabaseProvider.SQLite or DatabaseProvider.SqlServer or DatabaseProvider.Oracle => new SqlSugarDataService(name, options),
                _ => throw new DatabaseConfigurationException("不支持的数据库类型。")
            };
            _services[name] = service;
            return service;
        }
    }

    /// <summary>
    /// 取得默认连接的数据服务，可读取其数据库类型和连接名称。
    /// </summary>
    /// <returns>固定到所选数据库连接的数据服务。</returns>
    public IDataService CreateDefault()
    {
        DatabaseService.CheckOutsideCallback();
        lock (_gate)
        {
            ThrowIfDisposed();
            if (_defaultConnection is null)
                throw new DatabaseConfigurationException("多个连接时请配置 DefaultConnection，或调用 Create 显式选择数据库。");
            return Create(_connections[_defaultConnection].Provider, _defaultConnection);
        }
    }

    /// <summary>
    /// 检查实例是否已释放。
    /// </summary>
    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(DatabaseServiceFactory));
    }

    /// <summary>
    /// 将数据库文件路径转换为规范的完整路径。
    /// </summary>
    /// <param name="path">属性访问路径。</param>
    /// <param name="root">遍历或存储使用的根对象。</param>
    /// <returns>规范化后的数据库文件完整路径。</returns>
    private static string NormalizePath(string path, string root)
    {
        if (string.IsNullOrWhiteSpace(path) || path.StartsWith(':'))
            throw new DatabaseConfigurationException("本地数据库必须配置文件路径；测试请使用隔离的临时文件。");
        return Path.GetFullPath(Environment.ExpandEnvironmentVariables(path), root);
    }

    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose()
    {
        DatabaseService.CheckOutsideCallback();
        DatabaseService[] services;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            services = _services.Values.ToArray();
            _services.Clear();
        }
        List<Exception>? errors = null;
        foreach (var service in services)
        {
            try { service.Dispose(); }
            catch (Exception ex) { (errors ??= new()).Add(ex); }
        }
        if (errors is not null) throw new AggregateException("释放数据库连接失败。", errors);
    }
}
