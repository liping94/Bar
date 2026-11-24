using BarChip.Common.Serialization;
using BarChip.Flow.Configuration;
using BarChip.View.Services.Csv;
using BarChip.View.Services.Plots;
using BarChip.Common.Models;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using BarChip.View.Conditions;
using BarChip.View.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using FileOperation.Csv;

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
    Measurements = 1 << 5,
    Ea = 1 << 6,
    Grade = 1 << 7,
    Flow = 1 << 8,
    Plots = 1 << 9,
    // Bit 10 was the retired CSV configuration module.
    Qualification = 1 << 11,
    Temperature = 1 << 12,
    TemplateCsv = 1 << 13
}


/// <summary>列表信息仅从文件名和修改时间生成，不读取计划内容。</summary>
public sealed class TestModelInfo
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Code { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
    public string FileName => Name + TestPlanFile.Extension;
}

/// <summary>计划的测试参数、图表和模板共用同一个文件。</summary>
public sealed record TestModelPackage(TestModelInfo Info, ProcessCondition Condition,
    string ParameterPath, string PlotPath, string CsvTemplatePath = "")
{
    public ModelCopyModule TemplateDependencies { get; init; }
    public StationPlotConfigurationStore StationPlots { get; init; } = null!;
    internal CsvDocumentTemplate? CsvTemplate { get; init; }
}

/// <summary>文件名即计划名；只有查看、复制、启用和保存时才访问计划内容。</summary>
public sealed class TestModelStore
{
    private static readonly JsonSerializerSettings JsonSettings = ConfigurationJson.CreateSettings();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _root;
    private Guid _activeId;
    private bool _initialized;

    public TestModelStore(string? root = null)
    {
        _root = Path.GetFullPath(root ?? Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "Pss", "Storage", "TestPlans"));
    }

    private string ActivePath => Path.Combine(_root, ".active");
    private string PlanPath(TestModelInfo info) => Path.Combine(_root, info.FileName);

    /// <summary>启动只恢复当前使用的计划。</summary>
    public async Task<TestModelPackage> InitializeAsync()
    {
        await _gate.WaitAsync();
        try { await EnsureCatalogUnlockedAsync(); return await LoadUnlockedAsync(_activeId); }
        finally { _gate.Release(); }
    }

    /// <summary>只枚举文件名称和修改时间，未选中的损坏文件也不会影响列表。</summary>
    public async Task<IReadOnlyList<TestModelInfo>> ListAsync()
    {
        await _gate.WaitAsync();
        try { await EnsureCatalogUnlockedAsync(); return EnumeratePlans(); }
        finally { _gate.Release(); }
    }

    public async Task<TestModelPackage> LoadAsync(Guid id)
    {
        await _gate.WaitAsync();
        try { await EnsureCatalogUnlockedAsync(); return await LoadUnlockedAsync(id); }
        finally { _gate.Release(); }
    }

    /// <summary>硬件引用检查按需扫描计划，防止删除仍被引用的设备。</summary>
    public async Task<IReadOnlyList<(string Name, ProcessCondition Condition)>> ReadHardwareConditionsAsync()
    {
        await _gate.WaitAsync();
        try
        {
            await EnsureCatalogUnlockedAsync();
            var result = new List<(string, ProcessCondition)>();
            foreach (var info in EnumeratePlans())
                result.Add((info.Name, ReadCondition(await TestPlanFile.ReadAsync(PlanPath(info)))));
            return result;
        }
        finally { _gate.Release(); }
    }

    /// <summary>完整验证目标计划后才保存启动时使用的文件名。</summary>
    public async Task<TestModelPackage> ActivateAsync(Guid id)
    {
        await _gate.WaitAsync();
        try
        {
            await EnsureCatalogUnlockedAsync();
            var package = await LoadUnlockedAsync(id);
            if (_activeId != id) { await WriteActiveAsync(package.Info.FileName); _activeId = id; }
            return package;
        }
        finally { _gate.Release(); }
    }

    /// <summary>每次创建一个完整文件，复制时重建工位身份及相关引用。</summary>
    public async Task<TestModelPackage> CreateAsync(string name, string code, Guid? sourceId, ModelCopyModule modules)
    {
        await _gate.WaitAsync();
        try
        {
            await EnsureCatalogUnlockedAsync();
            name = name.Trim(); code = code.Trim();
            ValidatePlanName(name);
            if (code.Length is < 1 or > 32 || !System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Za-z0-9][A-Za-z0-9_-]*$"))
                throw new ArgumentException(Language.LangService.Instance.GetValue("UiModelCodeMustStartWithALetterOrNumber"));
            if (EnumeratePlans().Any(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException(Language.LangService.Instance.GetValue("UiThisModelNameAlreadyExists"));
            if (sourceId is null && modules != ModelCopyModule.None)
                throw new ArgumentException(Language.LangService.Instance.GetValue("UiBlankCreationCannotCopyParameters"));
            var source = sourceId is { } sourceKey ? await LoadUnlockedAsync(sourceKey) : null;
            if (source is not null && modules.HasFlag(ModelCopyModule.TemplateCsv)) modules |= source.TemplateDependencies;
            if ((modules & (ModelCopyModule.Grade | ModelCopyModule.Qualification)) != 0) modules |= ModelCopyModule.Measurements;
            if (modules.HasFlag(ModelCopyModule.Devices) || (modules & (ModelCopyModule.Liv | ModelCopyModule.Metering |
                ModelCopyModule.Measurements | ModelCopyModule.Ea | ModelCopyModule.Grade | ModelCopyModule.Qualification | ModelCopyModule.Temperature | ModelCopyModule.Plots | ModelCopyModule.Flow)) != 0)
                modules |= ModelCopyModule.Stations;
            if (source is not null && (modules & ~AvailableModules(source)) != 0)
                throw new ArgumentException(Language.LangService.Instance.GetValue("UiCopyScopeIncludesUnsavedModulesInTheSourceModel"));
            var stationIds = new Dictionary<Guid, Guid>();
            var condition = CopyCondition(source?.Condition, modules, stationIds);
            condition.NormalizeStations();
            var document = NewDocument(code, condition);
            if (source is not null && modules.HasFlag(ModelCopyModule.Plots))
                document["StationPlots"] = JObject.FromObject(stationIds.ToDictionary(pair => pair.Value, pair => source.StationPlots.Read(pair.Key)));
            if (source is not null && modules.HasFlag(ModelCopyModule.TemplateCsv))
            {
                var template = source.CsvTemplate
                    ?? throw new InvalidDataException(Language.LangService.Instance.GetValue("UiTheSourceModelHasNoTemplateExportConfiguration"));
                foreach (var binding in template.Columns.Select(c => c.Value).Where(v => v.Source == CsvValueSource.Test))
                {
                    if (!Guid.TryParse(binding.TestKey, out var oldId) || !stationIds.TryGetValue(oldId, out var newId))
                        throw new InvalidDataException(Language.LangService.Instance.GetValue("UiAReferencedStationNoLongerExistsRepairTheSource"));
                    binding.TestKey = newId.ToString("D");
                }
                if (template.Designer is { } editor)
                {
                    // 保留列顺序与测量点绑定，仅重映射工位身份。
                    var definition = CsvTemplateDefinition.Parse(editor);
                    definition.Remap(stationIds); template.Designer = definition.Json();
                }
                document["CsvTemplate"] = JObject.Parse(CsvDocumentJson.Serialize(template));
            }
            var fileName = name + TestPlanFile.Extension;
            await TestPlanFile.WriteAsync(Path.Combine(_root, fileName), document, overwrite: false);
            return await LoadUnlockedAsync(FileId(fileName));
        }
        finally { _gate.Release(); }
    }

    public async Task DeleteAsync(Guid id)
    {
        await _gate.WaitAsync();
        try
        {
            await EnsureCatalogUnlockedAsync();
            if (_activeId == id) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiSwitchToAnotherModelBeforeDeletingTheCurrentOne"));
            if (EnumeratePlans().Count <= 1) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiKeepAtLeastOneTestModel"));
            File.Delete(PlanPath(FindPlan(id)));
        }
        finally { _gate.Release(); }
    }

    /// <summary>片段更新保留其它模块在同一计划中保存的内容。</summary>
    public async Task SaveConditionAsync(Guid id, ProcessCondition condition)
    {
        var snapshot = JToken.Parse(JsonConvert.SerializeObject(condition, JsonSettings));
        await _gate.WaitAsync();
        try
        {
            await EnsureCatalogUnlockedAsync();
            await TestPlanFile.UpdateAsync(PlanPath(FindPlan(id)), document => document["Condition"] = snapshot);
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
        if (condition.StationConditions.Any(s => PointSourceCatalogue.Describe(s.GetType()).Any(source => source.Owner(s) is not null))) modules |= ModelCopyModule.Measurements;
        if (condition.StationConditions.Any(s => s.EaCondition is not null)) modules |= ModelCopyModule.Ea;
        if (condition.StationConditions.Any(s => s.Classification is not null)) modules |= ModelCopyModule.Grade;
        if (condition.StationConditions.Any(s => s.Qualification is not null)) modules |= ModelCopyModule.Qualification;
        if (condition.StationConditions.Any(s => s.TemperatureCondition is not null)) modules |= ModelCopyModule.Temperature;
        if (condition.StationConditions.Any(s => s.FlowConfiguration is not null)) modules |= ModelCopyModule.Flow;
        if (condition.StationConditions.Any(s => package.StationPlots.HasTypes(s.Id))) modules |= ModelCopyModule.Plots;
        if (package.CsvTemplate is not null) modules |= ModelCopyModule.TemplateCsv;
        return modules;
    }


    private async Task EnsureCatalogUnlockedAsync()
    {
        if (_initialized) return;
        Directory.CreateDirectory(_root);
        var plans = EnumeratePlans();
        if (plans.Count == 0)
        {
            var name = Language.LangService.Instance.GetValue("UiDefaultModel");
            await TestPlanFile.WriteAsync(Path.Combine(_root, name + TestPlanFile.Extension), NewDocument("DEFAULT", new ProcessCondition()), overwrite: false);
            plans = EnumeratePlans();
        }
        var activeFile = File.Exists(ActivePath) ? (await File.ReadAllTextAsync(ActivePath)).Trim() : "";
        var active = plans.FirstOrDefault(p => p.FileName.Equals(activeFile, StringComparison.OrdinalIgnoreCase)) ?? plans[0];
        if (!active.FileName.Equals(activeFile, StringComparison.OrdinalIgnoreCase)) await WriteActiveAsync(active.FileName);
        _activeId = active.Id;
        _initialized = true;
    }

    private IReadOnlyList<TestModelInfo> EnumeratePlans() => new DirectoryInfo(_root)
        .EnumerateFiles("*" + TestPlanFile.Extension, SearchOption.TopDirectoryOnly)
        .OrderBy(file => file.Name, StringComparer.OrdinalIgnoreCase)
        .Select(file => new TestModelInfo { Id = FileId(file.Name), Name = file.Name[..^TestPlanFile.Extension.Length], UpdatedAt = new DateTimeOffset(file.LastWriteTimeUtc) }).ToArray();

    private TestModelInfo FindPlan(Guid id) => EnumeratePlans().FirstOrDefault(info => info.Id == id)
        ?? throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiModelDoesNotExist"));

    // 文件名确定列表身份，无需读取文件内部 ID 或维护包含计划内容的索引。
    private static Guid FileId(string fileName) => new(SHA256.HashData(Encoding.UTF8.GetBytes(fileName.ToUpperInvariant())).AsSpan(0, 16));

    internal static void ValidatePlanName(string name)
    {
        if (name.Length is < 1 or > 48) throw new ArgumentException(Language.LangService.Instance.GetValue("UiModelNameMustContain148Characters"));
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith('.') || name.EndsWith(' ')
            || System.Text.RegularExpressions.Regex.IsMatch(name.Split('.')[0], "^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            throw new ArgumentException(Language.LangService.Instance.GetValue("UiInvalidTestPlanFileName"));
    }

    private static JObject NewDocument(string code, ProcessCondition condition) => new()
    {
        ["Version"] = 1, ["Code"] = code,
        ["Condition"] = JToken.Parse(JsonConvert.SerializeObject(condition, JsonSettings)),
        ["StationPlots"] = new JObject(), ["CsvTemplate"] = JValue.CreateNull()
    };

    private static ProcessCondition ReadCondition(JObject document)
    {
        if (document["Condition"] is not JObject content) throw new InvalidDataException("测试计划缺少参数配置。");
        var condition = JsonConvert.DeserializeObject<ProcessCondition>(content.ToString(), JsonSettings)
            ?? throw new InvalidDataException("测试计划参数为空。");
        condition.NormalizeStations();
        return condition;
    }

    private async Task<TestModelPackage> LoadUnlockedAsync(Guid id)
    {
        var info = FindPlan(id);
        var path = PlanPath(info);
        var document = await TestPlanFile.ReadAsync(path);
        var condition = ReadCondition(document);
        info.Code = document.Value<string>("Code") ?? "";
        var plots = new StationPlotConfigurationStore(path);
        await plots.InitializeAsync(condition.StationConditions.Select(s => s.Id));
        if (document["CsvTemplate"] is { Type: not JTokenType.Null } section && section is not JObject)
            throw new InvalidDataException("测试计划中的 CSV 模板结构无效。");
        var template = document["CsvTemplate"] is JObject templateJson ? CsvDocumentJson.Deserialize(templateJson.ToString()) : null;
        var bindings = template?.Columns.Select(c => c.Value).Where(v => v.Source == CsvValueSource.Test).ToArray() ?? [];
        var dependencies = bindings.Length == 0 ? ModelCopyModule.None : ModelCopyModule.Stations;
        if (bindings.Any(b => !string.IsNullOrEmpty(b.CollectionPath))) dependencies |= ModelCopyModule.Measurements;
        if (template?.Designer?["stations"] is JArray { Count: > 0 }) dependencies |= ModelCopyModule.Stations | ModelCopyModule.Measurements;
        return new(info, condition, path, path, path) { TemplateDependencies = dependencies, StationPlots = plots, CsvTemplate = template };
    }

    private async Task WriteActiveAsync(string fileName)
    {
        var temporary = ActivePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { await File.WriteAllTextAsync(temporary, fileName, new UTF8Encoding(false)); File.Move(temporary, ActivePath, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    /// <summary>复制配置并重建工位及信号身份。</summary>
    private static ProcessCondition CopyCondition(ProcessCondition? source, ModelCopyModule modules, Dictionary<Guid, Guid> stationIds)
    {
        var target = new ProcessCondition();
        if (source is null) return target;
        var detached = ConfigurationSnapshot.Capture(source);
        if (modules.HasFlag(ModelCopyModule.Run))
        {
            var run = detached.OperationCondition;
            target.OperationCondition.Mode = run.Mode;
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
                    LabelColor = old.Info?.LabelColor ?? StationLabelColors.ForIndex(0),
                    DeviceBindings = modules.HasFlag(ModelCopyModule.Devices) ? old.Info?.DeviceBindings.ToList() ?? new() : new() }
            };
            if (modules.HasFlag(ModelCopyModule.Liv)) station.LivCondition = old.LivCondition;
            if (modules.HasFlag(ModelCopyModule.Metering)) station.MeteringCondition = old.MeteringCondition;
            if (modules.HasFlag(ModelCopyModule.Measurements))
                foreach (var sourceDefinition in PointSourceCatalogue.Describe(old.GetType()))
                    sourceDefinition.Property.SetValue(station, sourceDefinition.Property.GetValue(old));
            if (modules.HasFlag(ModelCopyModule.Ea)) station.EaCondition = old.EaCondition;
            if (modules.HasFlag(ModelCopyModule.Grade)) station.Classification = old.Classification;
            if (modules.HasFlag(ModelCopyModule.Qualification)) station.Qualification = old.Qualification;
            if (modules.HasFlag(ModelCopyModule.Temperature))
            { station.TemperatureCondition = old.TemperatureCondition; station.TemperatureCalibration = old.TemperatureCalibration; }
            if (modules.HasFlag(ModelCopyModule.Flow)) station.FlowConfiguration = old.FlowConfiguration;
            target.StationConditions.Add(station);
            stationIds.Add(old.Id, station.Id);
        }
        // 工位 ID 全部生成后再映射发送目标，复制出来的计划只引用自己的工位。
        if (modules.HasFlag(ModelCopyModule.Flow))
            foreach (var station in target.StationConditions)
            foreach (var node in station.FlowConfiguration?.Nodes ?? Enumerable.Empty<BarChip.Flow.Configuration.FlowNode>())
            {
                if (node.GetActionId() != BarChip.Flow.Actions.PublishSignalAction.Id
                    || !node.Parameters.TryGetValue(nameof(BarChip.Flow.Actions.PublishSignalAction.Target), out var value)
                    || string.IsNullOrWhiteSpace(value)) continue;
                var address = BarChip.Flow.Runtime.FlowSignalAddress.Parse(value);
                if (stationIds.TryGetValue(address.StationId, out var newId))
                    node.Parameters[nameof(BarChip.Flow.Actions.PublishSignalAction.Target)] = (address with { StationId = newId }).ToString();
            }
        return target;
    }

}
