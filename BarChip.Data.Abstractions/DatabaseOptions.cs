namespace BarChip.Data.Abstractions;

public enum DatabaseProvider { SQLite, SqlServer, Oracle, LiteDB }

public sealed class DatabaseConnectionOptions
{
    public DatabaseProvider Provider { get; set; }
    public string ConnectionString { get; set; } = "";
    public int CommandTimeoutSeconds { get; set; } = 30;
}

public sealed class DatabaseOptions
{
    /// <summary>Connection selected by the factory's CreateDefault method. Create(provider) does not use this fallback.</summary>
    public string? DefaultConnection { get; set; }
    public Dictionary<string, DatabaseConnectionOptions> Connections { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static DatabaseOptions CreateDefault() => new()
    {
        DefaultConnection = "LocalSqlite",
        Connections = new(StringComparer.OrdinalIgnoreCase)
        {
            ["LocalSqlite"] = new()
            {
                Provider = DatabaseProvider.SQLite,
                ConnectionString = "Data Source=" + Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Pss", "Storage", "ProductionRecords.db")
            }
        }
    };
}
