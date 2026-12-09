namespace BarChip.Data.Abstractions;

public enum DatabaseProvider { SQLite, SqlServer, Oracle, LiteDB }

public sealed class DatabaseConnectionOptions
{
    /// <summary>
    /// 数据库类型。
    /// </summary>
    public DatabaseProvider Provider { get; set; }
    /// <summary>
    /// 数据库连接字符串。
    /// </summary>
    public string ConnectionString { get; set; } = "";
    /// <summary>
    /// 数据库命令超时时间，单位为秒。
    /// </summary>
    public int CommandTimeoutSeconds { get; set; } = 30;
}

public sealed class DatabaseOptions
{
    /// <summary>
    /// 仅供 CreateDefault 使用的默认连接名称。
    /// </summary>
    public string? DefaultConnection { get; set; }
    /// <summary>
    /// 连接配置集合。
    /// </summary>
    public Dictionary<string, DatabaseConnectionOptions> Connections { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 创建默认数据库连接配置。
    /// </summary>
    /// <returns>数据库连接与默认提供程序配置。</returns>
    public static DatabaseOptions CreateDefault() => new()
    {
        DefaultConnection = "LocalSqlite",
        Connections = new(StringComparer.OrdinalIgnoreCase)
        {
            ["LocalSqlite"] = new()
            {
                Provider = DatabaseProvider.SQLite,
                ConnectionString = "Data Source=" + Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Pss", "Storage", "ProductionRecords-v3.db")
            }
        }
    };
}
