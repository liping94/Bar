using BarChip.Data.Abstractions;
using LiteDB;
using Microsoft.Data.Sqlite;

namespace BarChip.Data;

/// <summary>Select a provider once; each returned service stays bound to one named connection.</summary>
public sealed class DatabaseServiceFactory : IDatabaseServiceFactory, IDisposable
{
    private readonly Dictionary<string, DatabaseConnectionOptions> _connections = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DatabaseService> _services = new(StringComparer.OrdinalIgnoreCase);
    private readonly string? _defaultConnection;
    private readonly object _gate = new();
    private bool _disposed;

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

    /// <summary>Reuse the service for this connection. If multiple connections match the provider, specify a name.</summary>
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

    /// <summary>Explicitly select the configured default; the returned service exposes its provider and name.</summary>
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

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(DatabaseServiceFactory));
    }

    private static string NormalizePath(string path, string root)
    {
        if (string.IsNullOrWhiteSpace(path) || path.StartsWith(':'))
            throw new DatabaseConfigurationException("本地数据库必须配置文件路径；测试请使用隔离的临时文件。");
        return Path.GetFullPath(Environment.ExpandEnvironmentVariables(path), root);
    }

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
