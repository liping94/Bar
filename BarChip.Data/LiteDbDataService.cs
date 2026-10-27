using BarChip.Data.Abstractions;
using LiteDB;

namespace BarChip.Data;

/// <summary>
/// 初始化 LiteDbDataService 实例。
/// </summary>
/// <param name="name">名称。</param>
/// <param name="options">配置选项。</param>
internal sealed class LiteDbDataService(string name, DatabaseConnectionOptions options) : DatabaseService(name, options)
{
    private LiteDatabase? _database;

    /// <summary>
    /// 打开固定连接上的数据库会话。
    /// </summary>
    /// <returns>固定连接上的数据库访问会话。</returns>
    protected override DatabaseSession OpenSession()
    {
        if (_database is null)
        {
            var connection = new ConnectionString(Options.ConnectionString);
            Directory.CreateDirectory(Path.GetDirectoryName(connection.Filename)!);
            var database = new LiteDatabase(connection, NativeMapping.CreateBsonMapper());
            try { _ = database.UserVersion; _database = database; }
            catch { database.Dispose(); throw; }
        }
        return new DatabaseSession(_database);
    }

    /// <summary>
    /// 释放数据库连接及其资源。
    /// </summary>
    protected override void DisposeConnection() => _database?.Dispose();
}
