using BarChip.Data.Abstractions;
using Microsoft.Data.Sqlite;
using SqlSugar;

namespace BarChip.Data;

/// <summary>
/// 初始化 SqlSugarDataService 实例。
/// </summary>
/// <param name="name">名称。</param>
/// <param name="options">配置选项。</param>
internal sealed class SqlSugarDataService(string name, DatabaseConnectionOptions options) : DatabaseService(name, options)
{
    /// <summary>
    /// 打开固定连接上的数据库会话。
    /// </summary>
    /// <returns>固定连接上的数据库访问会话。</returns>
    protected override DatabaseSession OpenSession()
    {
        if (Provider == DatabaseProvider.SQLite)
            Directory.CreateDirectory(Path.GetDirectoryName(new SqliteConnectionStringBuilder(Options.ConnectionString).DataSource)!);
        var client = new SqlSugarClient(new ConnectionConfig
        {
            ConfigId = Provider + ":" + ConnectionName,
            ConnectionString = Options.ConnectionString,
            DbType = Provider switch
            {
                DatabaseProvider.SQLite => SqlSugar.DbType.Sqlite,
                DatabaseProvider.SqlServer => SqlSugar.DbType.SqlServer,
                DatabaseProvider.Oracle => SqlSugar.DbType.Oracle,
                _ => throw new DatabaseConfigurationException("不支持的关系数据库类型。")
            },
            IsAutoCloseConnection = false,
            InitKeyType = InitKeyType.Attribute,
            ConfigureExternalServices = NativeMapping.CreateSqlMapping(Provider)
        });
        try
        {
            client.Ado.CommandTimeOut = Options.CommandTimeoutSeconds;
            client.Ado.Open();
            if (Provider == DatabaseProvider.SQLite)
                client.Ado.ExecuteCommand("PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;");
            return new DatabaseSession(client);
        }
        catch { client.Dispose(); throw; }
    }
}
