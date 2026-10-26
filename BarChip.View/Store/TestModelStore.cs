using System.IO;
using System.Text;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.Services;
using Newtonsoft.Json;

namespace BarChip.View.Store;

[Flags]
public enum ModelCopyModule
{
    None = 0,
    Run = 1 << 0,
    Stations = 1 << 1,
    Devices = 1 << 2,
    Liv = 1 << 3,
    Metering = 1 << 4,
    Spectrum = 1 << 5,
    Ea = 1 << 6,
    Grade = 1 << 7,
    Flow = 1 << 8,
    Plots = 1 << 9,
    Csv = 1 << 10,
    Qualification = 1 << 11,
    Temperature = 1 << 12
}

public sealed class TestModelInfo
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Code { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed record TestModelPackage(TestModelInfo Info, ProcessCondition Condition,
    string ParameterPath, string PlotPath, string CsvPath);

internal sealed class TestModelIndex
{
    public int Version { get; set; } = 1;
    public Guid ActiveId { get; set; }
    public List<TestModelInfo> Models { get; set; } = new();
}

/// <summary>Model configuration stays in files; measured production results use a separate SQLite store.</summary>
public sealed class TestModelStore
{
    private static readonly JsonSerializerSettings JsonSettings = new()
    {
        Formatting = Formatting.Indented,
        TypeNameHandling = TypeNameHandling.Auto
    };
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _root;
    private readonly string _legacyRoot;
    private TestModelIndex? _index;

    public TestModelStore(string? root = null, string? legacyRoot = null)
    {
        var storage = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pss", "Storage");
        _root = root ?? Path.Combine(storage, "TestModels");
        _legacyRoot = legacyRoot ?? storage;
    }

    private string IndexPath => Path.Combine(_root, "index.json");
    private string Folder(Guid id) => Path.Combine(_root, "models", id.ToString("N"));
    private string Param(Guid id) => Path.Combine(Folder(id), "Param.json");
    private string Plots(Guid id) => Path.Combine(Folder(id), "PlotTypes.json");
    private string Csv(Guid id) => Path.Combine(Folder(id), "CsvHeaderDesigner.json");

    public async Task<TestModelPackage> InitializeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_index is null)
            {
                if (File.Exists(IndexPath))
                {
                    _index = JsonConvert.DeserializeObject<TestModelIndex>(await File.ReadAllTextAsync(IndexPath))
                        ?? throw new InvalidDataException("测试型号索引为空。");
                    ValidateIndex(_index);
                }
                else await MigrateLegacyAsync();
            }
            return await LoadUnlockedAsync(_index!.ActiveId);
        }
        finally { _gate.Release(); }
    }

    public async Task<IReadOnlyList<TestModelInfo>> ListAsync()
    {
        await InitializeAsync();
        await _gate.WaitAsync();
        try { return _index!.Models.Select(CloneInfo).ToArray(); }
        finally { _gate.Release(); }
    }

    public async Task<TestModelPackage> LoadAsync(Guid id)
    {
        await InitializeAsync();
        await _gate.WaitAsync();
        try { return await LoadUnlockedAsync(id); }
        finally { _gate.Release(); }
    }

    public async Task<TestModelPackage> ActivateAsync(Guid id)
    {
        await InitializeAsync();
        await _gate.WaitAsync();
        try
        {
            var package = await LoadUnlockedAsync(id); // Validate all three files before changing the pointer.
            if (_index!.ActiveId != id)
            {
                var next = CloneIndex(_index);
                next.ActiveId = id;
                await WriteJsonAtomicAsync(IndexPath, next);
                _index = next;
            }
            return package;
        }
        finally { _gate.Release(); }
    }

    public async Task<TestModelPackage> CreateAsync(string name, string code, Guid? sourceId, ModelCopyModule modules)
    {
        await InitializeAsync();
        await _gate.WaitAsync();
        Guid id = Guid.NewGuid();
        var registered = false;
        try
        {
            name = name.Trim(); code = code.Trim();
            if (name.Length is < 1 or > 48) throw new ArgumentException("型号名称长度应为 1–48 个字符。");
            if (code.Length is < 1 or > 32 || !System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Za-z0-9][A-Za-z0-9_-]*$"))
                throw new ArgumentException("型号编码只能包含字母、数字、- 和 _，且必须以字母或数字开头。");
            if (_index!.Models.Any(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || m.Code.Equals(code, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("型号名称或编码已存在。");
            if (sourceId is null && modules != ModelCopyModule.None) throw new ArgumentException("空白创建不能复制参数。");
            var source = sourceId is { } sourceKey ? await LoadUnlockedAsync(sourceKey) : null;
            if (modules.HasFlag(ModelCopyModule.Devices) || (modules & (ModelCopyModule.Liv | ModelCopyModule.Metering |
                ModelCopyModule.Spectrum | ModelCopyModule.Ea | ModelCopyModule.Grade | ModelCopyModule.Qualification | ModelCopyModule.Temperature | ModelCopyModule.Flow)) != 0)
                modules |= ModelCopyModule.Stations;
            if (source is not null && (modules & ~AvailableModules(source)) != 0)
                throw new ArgumentException("复制范围包含来源型号未保存的模块。");
            var condition = CopyCondition(source?.Condition, modules);
            condition.NormalizeStations();
            Directory.CreateDirectory(Folder(id));
            await WriteJsonAtomicAsync(Param(id), condition);
            if (source is not null && modules.HasFlag(ModelCopyModule.Plots)) File.Copy(source.PlotPath, Plots(id));
            if (source is not null && modules.HasFlag(ModelCopyModule.Csv)) File.Copy(source.CsvPath, Csv(id));
            var info = new TestModelInfo { Id = id, Name = name, Code = code, UpdatedAt = DateTimeOffset.UtcNow };
            var next = CloneIndex(_index);
            next.Models.Insert(0, info);
            await WriteJsonAtomicAsync(IndexPath, next);
            _index = next;
            registered = true;
            return await LoadUnlockedAsync(id);
        }
        finally
        {
            if (!registered && Directory.Exists(Folder(id))) Directory.Delete(Folder(id), true);
            _gate.Release();
        }
    }

    public async Task DeleteAsync(Guid id)
    {
        await InitializeAsync();
        await _gate.WaitAsync();
        try
        {
            if (_index!.ActiveId == id) throw new InvalidOperationException("请先切换到其他型号再删除当前型号。");
            if (_index.Models.Count <= 1) throw new InvalidOperationException("至少保留一个测试型号。");
            if (_index.Models.All(m => m.Id != id)) throw new InvalidOperationException("型号不存在。");
            var next = CloneIndex(_index);
            next.Models.RemoveAll(m => m.Id == id);
            await WriteJsonAtomicAsync(IndexPath, next);
            _index = next;
            if (Directory.Exists(Folder(id))) Directory.Delete(Folder(id), true);
        }
        finally { _gate.Release(); }
    }

    public async Task SaveConditionAsync(Guid id, ProcessCondition condition)
    {
        var snapshot = JsonConvert.SerializeObject(condition, JsonSettings);
        await InitializeAsync();
        await _gate.WaitAsync();
        try
        {
            if (_index!.Models.All(m => m.Id != id)) throw new InvalidOperationException("型号不存在。");
            await WriteTextAtomicAsync(Param(id), snapshot);
            var next = CloneIndex(_index);
            next.Models.Single(m => m.Id == id).UpdatedAt = DateTimeOffset.UtcNow;
            await WriteJsonAtomicAsync(IndexPath, next);
            _index = next;
        }
        finally { _gate.Release(); }
    }

    public ModelCopyModule AvailableModules(TestModelPackage package)
    {
        var condition = package.Condition;
        var modules = ModelCopyModule.Run;
        if (condition.StationConditions.Count > 0) modules |= ModelCopyModule.Stations;
        if (condition.StationConditions.Any(s => s.Info?.DeviceBindings.Count > 0)) modules |= ModelCopyModule.Devices;
        if (condition.StationConditions.Any(s => s.LivCondition is not null)) modules |= ModelCopyModule.Liv;
        if (condition.StationConditions.Any(s => s.MeteringCondition is not null)) modules |= ModelCopyModule.Metering;
        if (condition.StationConditions.Any(s => s.SpectralCondition is not null)) modules |= ModelCopyModule.Spectrum;
        if (condition.StationConditions.Any(s => s.EaCondition is not null)) modules |= ModelCopyModule.Ea;
        if (condition.StationConditions.Any(s => s.Classification is not null)) modules |= ModelCopyModule.Grade;
        if (condition.StationConditions.Any(s => s.Qualification is not null)) modules |= ModelCopyModule.Qualification;
        if (condition.StationConditions.Any(s => s.TemperatureCondition is not null)) modules |= ModelCopyModule.Temperature;
        if (condition.StationConditions.Any(s => s.FlowConfiguration is not null)) modules |= ModelCopyModule.Flow;
        if (File.Exists(package.PlotPath)) modules |= ModelCopyModule.Plots;
        if (File.Exists(package.CsvPath)) modules |= ModelCopyModule.Csv;
        return modules;
    }

    private async Task MigrateLegacyAsync()
    {
        var info = new TestModelInfo { Id = Guid.NewGuid(), Name = "默认型号", Code = "DEFAULT", UpdatedAt = DateTimeOffset.UtcNow };
        Directory.CreateDirectory(Folder(info.Id));
        var oldParam = Path.Combine(_legacyRoot, "Param");
        var oldPlots = Path.Combine(_legacyRoot, "PlotTypes");
        var oldCsv = Path.Combine(_legacyRoot, "CsvHeaderDesigner.json");
        if (File.Exists(oldParam)) File.Copy(oldParam, Param(info.Id), true);
        else await WriteJsonAtomicAsync(Param(info.Id), new ProcessCondition());
        if (File.Exists(oldPlots)) File.Copy(oldPlots, Plots(info.Id), true);
        if (File.Exists(oldCsv)) File.Copy(oldCsv, Csv(info.Id), true);
        var candidate = new TestModelIndex { ActiveId = info.Id, Models = new() { info } };
        _index = candidate;
        try { await LoadUnlockedAsync(info.Id); await WriteJsonAtomicAsync(IndexPath, candidate); }
        catch { _index = null; throw; }
    }

    private async Task<TestModelPackage> LoadUnlockedAsync(Guid id)
    {
        var info = _index!.Models.FirstOrDefault(m => m.Id == id)
            ?? throw new InvalidOperationException("型号不存在。");
        if (!File.Exists(Param(id))) throw new InvalidDataException($"型号“{info.Name}”的参数文件不存在。");
        var condition = JsonConvert.DeserializeObject<ProcessCondition>(await File.ReadAllTextAsync(Param(id)), JsonSettings)
            ?? throw new InvalidDataException($"型号“{info.Name}”的参数文件为空。");
        condition.NormalizeStations();
        await new PlotTypeConfigurationService(Plots(id)).InitializeAsync();
        if (File.Exists(Csv(id))) await new CsvDesignerStore(Csv(id)).LoadAsync();
        return new(CloneInfo(info), condition, Param(id), Plots(id), Csv(id));
    }

    private static ProcessCondition CopyCondition(ProcessCondition? source, ModelCopyModule modules)
    {
        var target = new ProcessCondition();
        if (source is null) return target;
        var detached = FlowEditorServices.CaptureSnapshot(source);
        if (modules.HasFlag(ModelCopyModule.Run))
        {
            var run = detached.OperationCondition;
            target.OperationCondition.Mode = run.Mode;
            target.OperationCondition.ChipsPerBar = run.ChipsPerBar;
            target.OperationCondition.MagazineColumns = run.MagazineColumns;
            target.OperationCondition.SlotsPerColumn = run.SlotsPerColumn;
            target.OperationCondition.MagazineTypes = run.MagazineTypes;
            target.OperationCondition.SelectedMagazineTypeId = run.SelectedMagazineTypeId;
        }
        if (!modules.HasFlag(ModelCopyModule.Stations)) return target;
        foreach (var old in detached.StationConditions)
        {
            var station = new StationCondition
            {
                Id = Guid.NewGuid(),
                Info = new StationInfo { Description = old.Info?.Description, Prefix = old.Info?.Prefix, Index = old.Info?.Index ?? 0,
                    DeviceBindings = modules.HasFlag(ModelCopyModule.Devices) ? old.Info?.DeviceBindings.ToList() ?? new() : new() }
            };
            if (modules.HasFlag(ModelCopyModule.Liv)) station.LivCondition = old.LivCondition;
            if (modules.HasFlag(ModelCopyModule.Metering)) station.MeteringCondition = old.MeteringCondition;
            if (modules.HasFlag(ModelCopyModule.Spectrum)) station.SpectralCondition = old.SpectralCondition;
            if (modules.HasFlag(ModelCopyModule.Ea)) station.EaCondition = old.EaCondition;
            if (modules.HasFlag(ModelCopyModule.Grade)) station.Classification = old.Classification;
            if (modules.HasFlag(ModelCopyModule.Qualification)) station.Qualification = old.Qualification;
            if (modules.HasFlag(ModelCopyModule.Temperature)) station.TemperatureCondition = old.TemperatureCondition;
            if (modules.HasFlag(ModelCopyModule.Flow)) station.FlowConfiguration = old.FlowConfiguration;
            target.StationConditions.Add(station);
        }
        return target;
    }

    private static void ValidateIndex(TestModelIndex index)
    {
        if (index.Version != 1 || index.Models.Count == 0 || index.Models.All(m => m.Id != index.ActiveId) ||
            index.Models.Any(m => m.Id == Guid.Empty || string.IsNullOrWhiteSpace(m.Name) || string.IsNullOrWhiteSpace(m.Code)) ||
            index.Models.Select(m => m.Id).Distinct().Count() != index.Models.Count ||
            index.Models.Select(m => m.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != index.Models.Count ||
            index.Models.Select(m => m.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count() != index.Models.Count)
            throw new InvalidDataException("测试型号索引无效。");
    }

    private static TestModelInfo CloneInfo(TestModelInfo info) => new() { Id = info.Id, Name = info.Name, Code = info.Code, UpdatedAt = info.UpdatedAt };
    private static TestModelIndex CloneIndex(TestModelIndex index) => new() { Version = index.Version, ActiveId = index.ActiveId, Models = index.Models.Select(CloneInfo).ToList() };
    private static Task WriteJsonAtomicAsync(string path, object value) => WriteTextAtomicAsync(path, JsonConvert.SerializeObject(value, JsonSettings));
    private static async Task WriteTextAtomicAsync(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, text, new UTF8Encoding(false));
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
