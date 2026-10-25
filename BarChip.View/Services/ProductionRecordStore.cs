using System.IO;
using Microsoft.Data.Sqlite;
using Newtonsoft.Json;

namespace BarChip.View.Services;

public sealed record ProductionTestRecord(Guid Id, DateTimeOffset TimeUtc, Guid ModelId, string ModelCode,
    Guid BarId, string Box, int SlotNumber, string BarName, int ChipNumber, int ChipCount,
    IReadOnlyList<Guid> ExpectedStations, Guid StationId, string StationName, int Mode, bool? Passed,
    double? Power, double? Voltage, double? Wavelength, string Product, string Batch, string Wafer, string GradesJson);

public sealed record ProductionSummary(int CompletedBars, int TotalChips, int OkChips, int NgChips, int UnjudgedChips)
{
    public string Yield => OkChips + NgChips == 0 ? "—" : $"{100d * OkChips / (OkChips + NgChips):F1}%";
}

public interface IProductionRecordStore
{
    Task InitializeAsync();
    void Append(ProductionTestRecord record);
    void MarkBarCompleted(Guid barId, DateTimeOffset timeUtc);
    Task<ProductionSummary> QueryAsync(DateTimeOffset startUtc, DateTimeOffset endUtcExclusive);
}

/// <summary>Only scalar production facts are stored here. Curves, editor settings and logs remain outside SQLite.</summary>
public sealed class SqliteProductionRecordStore : IProductionRecordStore
{
    private readonly string _path;
    private readonly object _writeGate = new();
    private bool _initialized;

    public SqliteProductionRecordStore() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pss", "Storage", "ProductionRecords.db")) { }

    internal SqliteProductionRecordStore(string path) => _path = path;

    public Task InitializeAsync() => Task.Run(() =>
    {
        lock (_writeGate)
        {
            if (_initialized) return;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
            using var db = Open();
            using (var version = db.CreateCommand())
            {
                version.CommandText = "PRAGMA user_version";
                if (Convert.ToInt32(version.ExecuteScalar()) > 2)
                    throw new InvalidDataException("生产记录数据库版本高于当前程序，不能覆盖。");
            }
            using var command = db.CreateCommand();
            command.CommandText = """
                PRAGMA journal_mode=WAL;
                PRAGMA foreign_keys=ON;
                PRAGMA busy_timeout=5000;
                CREATE TABLE IF NOT EXISTS ProductionBars (
                    BarId TEXT PRIMARY KEY, ChipCount INTEGER NOT NULL, ExpectedStationsJson TEXT NOT NULL,
                    CompletedAtUtc INTEGER NULL);
                CREATE TABLE IF NOT EXISTS TestResults (
                    Id TEXT PRIMARY KEY, TimeUtc INTEGER NOT NULL, ModelId TEXT NOT NULL, ModelCode TEXT NOT NULL,
                    BarId TEXT NOT NULL, Box TEXT NOT NULL, SlotNumber INTEGER NOT NULL, BarName TEXT NOT NULL,
                    ChipNumber INTEGER NOT NULL, StationId TEXT NOT NULL, StationName TEXT NOT NULL, Mode INTEGER NOT NULL,
                    ExpectedStationsJson TEXT NOT NULL DEFAULT '[]',
                    Passed INTEGER NULL, Power REAL NULL, Voltage REAL NULL, Wavelength REAL NULL,
                    Product TEXT NOT NULL, Batch TEXT NOT NULL, Wafer TEXT NOT NULL, GradesJson TEXT NOT NULL,
                    FOREIGN KEY(BarId) REFERENCES ProductionBars(BarId));
                CREATE INDEX IF NOT EXISTS IX_TestResults_BarChip ON TestResults(BarId, ChipNumber, TimeUtc DESC);
                CREATE INDEX IF NOT EXISTS IX_TestResults_Time ON TestResults(TimeUtc);
                CREATE INDEX IF NOT EXISTS IX_ProductionBars_Completed ON ProductionBars(CompletedAtUtc);
                """;
            command.ExecuteNonQuery();
            using (var columns = db.CreateCommand())
            {
                columns.CommandText = "PRAGMA table_info(TestResults)";
                using var reader = columns.ExecuteReader();
                var hasExpected = false;
                while (reader.Read()) hasExpected |= reader.GetString(1) == "ExpectedStationsJson";
                reader.Close();
                if (!hasExpected)
                {
                    using var migrate = db.CreateCommand();
                    migrate.CommandText = """
                        ALTER TABLE TestResults ADD COLUMN ExpectedStationsJson TEXT NOT NULL DEFAULT '[]';
                        UPDATE TestResults SET ExpectedStationsJson =
                            (SELECT ExpectedStationsJson FROM ProductionBars WHERE ProductionBars.BarId = TestResults.BarId);
                        """;
                    migrate.ExecuteNonQuery();
                }
            }
            using (var version = db.CreateCommand())
            {
                version.CommandText = "PRAGMA user_version=2";
                version.ExecuteNonQuery();
            }
            _initialized = true;
        }
    });

    public void Append(ProductionTestRecord record)
    {
        EnsureInitialized();
        lock (_writeGate)
        {
            using var db = Open();
            using var transaction = db.BeginTransaction();
            using (var insertBar = db.CreateCommand())
            {
                insertBar.Transaction = transaction;
                insertBar.CommandText = "INSERT OR IGNORE INTO ProductionBars(BarId,ChipCount,ExpectedStationsJson) VALUES($id,$count,$stations)";
                insertBar.Parameters.AddWithValue("$id", record.BarId.ToString("N"));
                insertBar.Parameters.AddWithValue("$count", record.ChipCount);
                insertBar.Parameters.AddWithValue("$stations", JsonConvert.SerializeObject(record.ExpectedStations));
                insertBar.ExecuteNonQuery();
            }
            using (var insert = db.CreateCommand())
            {
                insert.Transaction = transaction;
                insert.CommandText = """
                    INSERT INTO TestResults(Id,TimeUtc,ModelId,ModelCode,BarId,Box,SlotNumber,BarName,ChipNumber,
                        StationId,StationName,Mode,ExpectedStationsJson,Passed,Power,Voltage,Wavelength,Product,Batch,Wafer,GradesJson)
                    VALUES($id,$time,$model,$code,$bar,$box,$slot,$name,$chip,$station,$stationName,$mode,$expected,
                        $passed,$power,$voltage,$wavelength,$product,$batch,$wafer,$grades)
                    ON CONFLICT(Id) DO NOTHING
                    """;
                Add(insert, "$id", record.Id.ToString("N"));
                Add(insert, "$time", record.TimeUtc.UtcDateTime.Ticks);
                Add(insert, "$model", record.ModelId.ToString("N"));
                Add(insert, "$code", record.ModelCode);
                Add(insert, "$bar", record.BarId.ToString("N"));
                Add(insert, "$box", record.Box);
                Add(insert, "$slot", record.SlotNumber);
                Add(insert, "$name", record.BarName);
                Add(insert, "$chip", record.ChipNumber);
                Add(insert, "$station", record.StationId.ToString("N"));
                Add(insert, "$stationName", record.StationName);
                Add(insert, "$mode", record.Mode);
                Add(insert, "$expected", JsonConvert.SerializeObject(record.ExpectedStations));
                Add(insert, "$passed", record.Passed is null ? null : record.Passed.Value ? 1 : 0);
                Add(insert, "$power", record.Power);
                Add(insert, "$voltage", record.Voltage);
                Add(insert, "$wavelength", record.Wavelength);
                Add(insert, "$product", record.Product);
                Add(insert, "$batch", record.Batch);
                Add(insert, "$wafer", record.Wafer);
                Add(insert, "$grades", record.GradesJson);
                if (insert.ExecuteNonQuery() == 0)
                {
                    transaction.Commit(); // A retry of an already committed event is idempotent.
                    return;
                }
            }
            transaction.Commit();
        }
    }

    public void MarkBarCompleted(Guid barId, DateTimeOffset timeUtc)
    {
        EnsureInitialized();
        lock (_writeGate)
        {
            using var db = Open();
            using var command = db.CreateCommand();
            command.CommandText = "UPDATE ProductionBars SET CompletedAtUtc=COALESCE(CompletedAtUtc,$time) WHERE BarId=$id";
            Add(command, "$time", timeUtc.UtcDateTime.Ticks);
            Add(command, "$id", barId.ToString("N"));
            command.ExecuteNonQuery();
        }
    }

    public Task<ProductionSummary> QueryAsync(DateTimeOffset startUtc, DateTimeOffset endUtcExclusive) => Task.Run(() =>
    {
        EnsureInitialized();
        if (endUtcExclusive <= startUtc) throw new ArgumentException("统计结束时间必须晚于开始时间。");
        using var db = Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            SELECT r.BarId, r.ChipNumber, r.StationId, r.Mode, r.Passed, r.ExpectedStationsJson
            FROM TestResults r
            WHERE r.TimeUtc >= $start AND r.TimeUtc < $end
            ORDER BY r.TimeUtc, r.rowid
            """;
        Add(command, "$start", startUtc.UtcDateTime.Ticks);
        Add(command, "$end", endUtcExclusive.UtcDateTime.Ticks);
        var chips = new Dictionary<(string Bar, int Chip), (int Mode, bool? Passed,
            HashSet<Guid> Expected, Dictionary<Guid, bool?> Stations)>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var key = (reader.GetString(0), reader.GetInt32(1));
            var station = Guid.Parse(reader.GetString(2));
            var mode = reader.GetInt32(3);
            bool? passed = reader.IsDBNull(4) ? null : reader.GetInt32(4) != 0;
            if (!chips.TryGetValue(key, out var chip))
                chip = (mode, passed, new HashSet<Guid>(), new Dictionary<Guid, bool?>());
            chip.Stations[station] = passed;
            chips[key] = (mode, passed,
                JsonConvert.DeserializeObject<Guid[]>(reader.GetString(5))?.ToHashSet() ?? new(), chip.Stations);
        }
        reader.Close();
        var total = chips.Count; var ok = 0; var ng = 0; var unjudged = 0;
        foreach (var chip in chips.Values)
        {
            // Independent runs have one verdict per Chip; the latest station event wins.
            // Sequential runs need a verdict from every configured station in the selected time range.
            bool? passed = chip.Mode == 1 ? chip.Passed :
                chip.Expected.Count == 0 || chip.Expected.Any(id => !chip.Stations.ContainsKey(id)) ? null :
                chip.Expected.Any(id => chip.Stations[id] == false) ? false :
                chip.Expected.All(id => chip.Stations[id] == true) ? true : null;
            if (passed == true) ok++;
            else if (passed == false) ng++;
            else unjudged++;
        }
        using var bars = db.CreateCommand();
        bars.CommandText = "SELECT COUNT(*) FROM ProductionBars WHERE CompletedAtUtc >= $start AND CompletedAtUtc < $end";
        Add(bars, "$start", startUtc.UtcDateTime.Ticks);
        Add(bars, "$end", endUtcExclusive.UtcDateTime.Ticks);
        return new ProductionSummary(Convert.ToInt32(bars.ExecuteScalar()), total, ok, ng, unjudged);
    });

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _path, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = true }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;";
        command.ExecuteNonQuery();
        return db;
    }

    private void EnsureInitialized()
    {
        if (!_initialized) InitializeAsync().GetAwaiter().GetResult();
    }

    private static void Add(SqliteCommand command, string name, object? value) => command.Parameters.AddWithValue(name, value ?? DBNull.Value);
}

/// <summary>Kept for existing isolated VM tests; the production application injects SQLite.</summary>
internal sealed class InMemoryProductionRecordStore : IProductionRecordStore
{
    private readonly List<ProductionTestRecord> _events = new();
    private readonly Dictionary<Guid, DateTimeOffset> _completed = new();
    public Task InitializeAsync() => Task.CompletedTask;
    public void Append(ProductionTestRecord record)
    {
        if (_events.All(item => item.Id != record.Id)) _events.Add(record);
    }
    public void MarkBarCompleted(Guid id, DateTimeOffset time) => _completed.TryAdd(id, time);
    public Task<ProductionSummary> QueryAsync(DateTimeOffset start, DateTimeOffset end)
    {
        var grouped = _events.Where(r => r.TimeUtc >= start && r.TimeUtc < end)
            .OrderBy(r => r.TimeUtc).GroupBy(r => (r.BarId, r.ChipNumber)).ToArray();
        var ok = 0; var ng = 0; var unjudged = 0;
        foreach (var group in grouped)
        {
            var last = group.Last();
            var stations = group.GroupBy(r => r.StationId).ToDictionary(g => g.Key, g => g.Last().Passed);
            bool? result = last.Mode == 1 ? last.Passed :
                last.ExpectedStations.Count == 0 || last.ExpectedStations.Any(id => !stations.ContainsKey(id)) ? null :
                last.ExpectedStations.Any(id => stations[id] == false) ? false :
                last.ExpectedStations.All(id => stations[id] == true) ? true : null;
            if (result == true) ok++;
            else if (result == false) ng++;
            else unjudged++;
        }
        return Task.FromResult(new ProductionSummary(_completed.Values.Count(t => t >= start && t < end),
            grouped.Length, ok, ng, unjudged));
    }
}
