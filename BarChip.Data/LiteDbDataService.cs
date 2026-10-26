using BarChip.Data.Abstractions;
using LiteDB;

namespace BarChip.Data;

internal sealed class LiteDbDataService(string name, DatabaseConnectionOptions options) : DatabaseService(name, options)
{
    private LiteDatabase? _database;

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

    protected override void DisposeConnection() => _database?.Dispose();
}
