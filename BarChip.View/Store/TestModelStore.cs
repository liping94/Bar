using BarChip.Common.Serialization;
using BarChip.Flow.Configuration;
using BarChip.View.Services.Csv;
using BarChip.View.Services.Plots;
using BarChip.Common.Models;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.Models.Operation;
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
    Measurements = 1 << 5,
    Ea = 1 << 6,
    Grade = 1 << 7,
    Flow = 1 << 8,
    Plots = 1 << 9,
    // Bit 10 was the retired CSV configuration module.
    Qualification = 1 << 11,
    Temperature = 1 << 12,
    TemplateCsv = 1 << 13,
    IrVr = 1 << 14,
    Soa = 1 << 15,
    Divergence = 1 << 16,
    CommonTest = 1 << 17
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
    private bool FlowNeedsLiv => Condition.StationConditions.Any(station => station.LivConditions.Count > 0
        && station.FlowConfiguration?.Nodes.Any(node =>
            Flow.Operation.FlowActionMetadataIndex.MatchesResultPointSource(node.GetActionId(), LivScanResult.SourceId)) == true);
    private bool GradeNeedsLiv => Condition.StationConditions.Any(station => station.LivVfPoints.Length > 0
        && (station.Classification.EnabledMetricKeys.Any(TestModelStore.IsVfField)
            || station.Classification.Rules.Any(rule => rule.Target?.CollectionId == VfPoint.SourceId)));
    private bool QualificationNeedsLiv => Condition.StationConditions.Any(station => station.LivVfPoints.Length > 0
        && (station.Qualification.EnabledMetricKeys.Any(TestModelStore.IsVfField)
            || station.Qualification.Rules.Any(rule => rule.Target?.CollectionId == VfPoint.SourceId)));
    internal ModelCopyModule LivRequiredBy => (FlowNeedsLiv ? ModelCopyModule.Flow : ModelCopyModule.None)
        | (GradeNeedsLiv ? ModelCopyModule.Grade : ModelCopyModule.None)
        | (QualificationNeedsLiv ? ModelCopyModule.Qualification : ModelCopyModule.None);
    internal bool GradeNeedsFlow => Condition.StationConditions.Any(station =>
        station.Classification.EnabledMetricKeys.Any(TestModelStore.IsLivField)
        || station.Classification.Rules.Any(rule => rule.Target?.CollectionId == LivScanResult.SourceId));
    internal bool QualificationNeedsFlow => Condition.StationConditions.Any(station =>
        station.Qualification.EnabledMetricKeys.Any(TestModelStore.IsLivField)
        || station.Qualification.Rules.Any(rule => rule.Target?.CollectionId == LivScanResult.SourceId));
    public StationPlotConfigurationStore StationPlots { get; init; } = null!;
    internal CsvDocumentTemplate? CsvTemplate { get; init; }
    internal ILookup<Guid, PropertyInfo>? AdditionalTemplateConfiguration { get; init; }
}

/// <summary>文件名即计划名；只有查看、复制、启用和保存时才访问计划内容。</summary>
public sealed class TestModelStore(string? root = null)
{
    private static readonly JsonSerializerSettings JsonSettings = ConfigurationJson.CreateSettings();
    private static readonly IReadOnlyDictionary<string, (PropertyInfo Property, ModelCopyModule Module)> StationModules =
        new (string Name, ModelCopyModule Module)[]
        {
            (nameof(StationTestSettings.LivConditions), ModelCopyModule.Liv),
            (nameof(StationTestSettings.DivergenceCondition), ModelCopyModule.Divergence),
            (nameof(StationTestSettings.EaConditions), ModelCopyModule.Ea),
            (nameof(StationTestSettings.IrVrCondition), ModelCopyModule.IrVr),
            (nameof(StationTestSettings.SoaConditions), ModelCopyModule.Soa),
            (nameof(StationTestSettings.TemperatureCondition), ModelCopyModule.Temperature),
            (nameof(StationTestSettings.TemperatureCalibration), ModelCopyModule.Temperature)
        }.ToDictionary(entry => entry.Name,
            entry => (typeof(StationTestSettings).GetProperty(entry.Name)!, entry.Module), StringComparer.Ordinal);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _root = Path.GetFullPath(root ?? Path.Combine(Environment.GetFolderPath(
       Environment.SpecialFolder.LocalApplicationData), "Pss", "Storage", "TestPlans"));
    private Guid _activeId;
    private bool _initialized;

    private string ActivePath => Path.Combine(_root, ".active");
    private string PlanPath(TestModelInfo info) => Path.Combine(_root, info.FileName);

    /// <summary>启动只恢复当前使用的计划。</summary>
    public async Task<TestModelPackage> InitializeAsync()
    {
        await _gate.WaitAsync();
        try { await EnsureCatalogUnlockedAsync(); return await LoadUnlockedAsync(_activeId, includeCsvDetails: false); }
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
            if ((modules.HasFlag(ModelCopyModule.Grade) && source?.GradeNeedsFlow == true)
                || (modules.HasFlag(ModelCopyModule.Qualification) && source?.QualificationNeedsFlow == true))
                modules |= ModelCopyModule.Flow;
            if (source is not null && (modules & source.LivRequiredBy) != 0) modules |= ModelCopyModule.Liv;
            if (modules.HasFlag(ModelCopyModule.Devices) || (modules & (ModelCopyModule.Liv |
                ModelCopyModule.Measurements | ModelCopyModule.Ea | ModelCopyModule.IrVr | ModelCopyModule.Soa | ModelCopyModule.Divergence |
                ModelCopyModule.Grade | ModelCopyModule.Qualification | ModelCopyModule.Temperature | ModelCopyModule.Plots | ModelCopyModule.Flow)) != 0)
                modules |= ModelCopyModule.Stations;
            if (source is not null && (modules & ~AvailableModules(source)) != 0)
                throw new ArgumentException(Language.LangService.Instance.GetValue("UiCopyScopeIncludesUnsavedModulesInTheSourceModel"));
            var stationIds = new Dictionary<Guid, Guid>();
            var additionalConfiguration = modules.HasFlag(ModelCopyModule.TemplateCsv) ? source?.AdditionalTemplateConfiguration : null;
            var condition = CopyCondition(source?.Condition, modules, stationIds, additionalConfiguration);
            condition.NormalizeStations();
            var document = NewDocument(code, condition);
            if (source is not null && modules.HasFlag(ModelCopyModule.Plots))
                document["StationPlots"] = JObject.FromObject(stationIds.ToDictionary(pair => pair.Value, pair => source.StationPlots.Read(pair.Key)));
            if (source is not null && modules.HasFlag(ModelCopyModule.TemplateCsv))
            {
                var template = source.CsvTemplate
                    ?? throw new InvalidDataException(Language.LangService.Instance.GetValue("UiTheSourceModelHasNoTemplateExportConfiguration"));
                var definition = CsvTemplateDefinition.Parse(template.Designer!);
                // 新计划拥有自己的工位身份。列绑定和文件开头占位符都必须跟随重映射。
                definition.Remap(stationIds);
                definition.CaptureSources(new CsvTemplateCatalog(condition));
                document["CsvTemplate"] = JObject.Parse(CsvDocumentJson.Serialize(definition.Compile()));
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
    public Task SaveConditionAsync(Guid id, ProcessCondition condition, bool preservePreflight = false)
    {
        var snapshot = JObject.FromObject(condition, JsonSerializer.Create(JsonSettings));
        return UpdateConditionAsync(id, document =>
        {
            if (preservePreflight && document["Condition"]?[nameof(ProcessCondition.PreflightFlow)] is { Type: JTokenType.Object } saved)
                snapshot[nameof(ProcessCondition.PreflightFlow)] = saved.DeepClone();
            document["Condition"] = snapshot;
        });
    }

    internal Task SavePreflightAsync(Guid id, FlowConfiguration graph)
    {
        var snapshot = JObject.FromObject(graph, JsonSerializer.Create(JsonSettings));
        return UpdateConditionAsync(id, document =>
        {
            if (document["Condition"] is not JObject condition)
                throw new InvalidDataException("测试计划缺少参数配置。");
            condition[nameof(ProcessCondition.PreflightFlow)] = snapshot;
        });
    }

    internal Task SaveResultColumnsAsync(Guid id, OperationResultLayout? layout)
    {
        var snapshot = layout is null ? null : JObject.FromObject(layout, JsonSerializer.Create(JsonSettings));
        return UpdateConditionAsync(id, document =>
        {
            if (document["Condition"] is not JObject condition)
                throw new InvalidDataException("测试计划缺少参数配置。");
            condition.Remove("ResultColumns");
            if (snapshot is not null) condition[nameof(ProcessCondition.ResultColumnLayout)] = snapshot;
            else condition.Remove(nameof(ProcessCondition.ResultColumnLayout));
        });
    }

    private async Task UpdateConditionAsync(Guid id, Action<JObject> update)
    {
        await _gate.WaitAsync();
        try
        {
            await EnsureCatalogUnlockedAsync();
            await TestPlanFile.UpdateAsync(PlanPath(FindPlan(id)), update);
        }
        finally { _gate.Release(); }
    }

    public ModelCopyModule AvailableModules(TestModelPackage package)
    {
        var condition = package.Condition;
        var modules = ModelCopyModule.Run | ModelCopyModule.CommonTest;
        if (condition.StationConditions.Count > 0) modules |= ModelCopyModule.Stations;
        if (condition.StationConditions.Any(s => s.Info?.DeviceBindings.Count > 0)) modules |= ModelCopyModule.Devices;
        if (condition.StationConditions.Any(s => s.LivConditions.Count > 0)) modules |= ModelCopyModule.Liv;
        if (condition.StationConditions.Any(s => PointSourceCatalogue.Sources.Any(source => !source.IsComputed && source.HasSource(s)))) modules |= ModelCopyModule.Measurements;
        if (condition.StationConditions.Count > 0) modules |= ModelCopyModule.Divergence;
        if (condition.StationConditions.Any(s => s.EaConditions.Count > 0)) modules |= ModelCopyModule.Ea;
        if (condition.StationConditions.Count > 0) modules |= ModelCopyModule.IrVr;
        if (condition.StationConditions.Any(s => s.SoaConditions.Count > 0)) modules |= ModelCopyModule.Soa;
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
            await TestPlanFile.WriteAsync(
                Path.Combine(_root, name + TestPlanFile.Extension),
                NewDocument("DEFAULT", CreateDefaultCondition()),
                overwrite: false);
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
        ["StationPlots"] = new JObject(), ["CsvTemplate"] = JValue.CreateNull(),
        ["DefaultStationInitializationComplete"] = true
    };

    private static ProcessCondition CreateDefaultCondition()
    {
        var condition = new ProcessCondition();
        condition.StationConditions.Add(CreateDefaultStation());
        return condition;
    }

    private static StationCondition CreateDefaultStation() => new()
    {
        Id = Guid.NewGuid(),
        Info = new StationInfo
        {
            Description = Language.LangService.Instance.Format("UiStation02", 1),
            Prefix = string.Empty,
            Index = 0,
            IsEnabled = true,
            LabelColor = StationLabelColors.ForIndex(0)
        }
    };

    private static ProcessCondition ReadCondition(JObject document)
    {
        if (document["Condition"] is not JObject content) throw new InvalidDataException("测试计划缺少参数配置。");
        var condition = content.ToObject<ProcessCondition>(JsonSerializer.Create(JsonSettings))
            ?? throw new InvalidDataException("测试计划参数为空。");
        condition.NormalizeStations();
        return condition;
    }

    private async Task<TestModelPackage> LoadUnlockedAsync(Guid id, bool includeCsvDetails = true)
    {
        var info = FindPlan(id);
        var path = PlanPath(info);
        var document = await TestPlanFile.ReadAsync(path);
        var condition = ReadCondition(document);
        info.Code = document.Value<string>("Code") ?? "";
        if (info.Code.Equals("DEFAULT", StringComparison.OrdinalIgnoreCase) &&
            document.Value<bool?>("DefaultStationInitializationComplete") != true)
        {
            if (condition.StationConditions.Count == 0)
                condition.StationConditions.Add(CreateDefaultStation());

            var stations = JArray.FromObject(condition.StationConditions, JsonSerializer.Create(JsonSettings));
            await TestPlanFile.UpdateAsync(path, current =>
            {
                if (current.Value<bool?>("DefaultStationInitializationComplete") == true)
                    return;

                if (current["Condition"] is not JObject savedCondition)
                    throw new InvalidDataException("测试计划缺少参数配置。");

                var savedStations = savedCondition[nameof(ProcessCondition.StationConditions)] as JArray;
                if (savedStations is null || savedStations.Count == 0)
                    savedCondition[nameof(ProcessCondition.StationConditions)] = stations;

                current["DefaultStationInitializationComplete"] = true;
            });
            document = await TestPlanFile.ReadAsync(path);
            condition = ReadCondition(document);
        }

        var plots = new StationPlotConfigurationStore(path);
        plots.InitializeFromPlan(document);
        if (document["CsvTemplate"] is { Type: not JTokenType.Null } section && section is not JObject)
            throw new InvalidDataException("测试计划中的 CSV 模板结构无效。");
        CsvDocumentTemplate? template = null;
        var dependencies = ModelCopyModule.None;
        ILookup<Guid, PropertyInfo>? additionalConfiguration = null;
        if (document["CsvTemplate"] is JObject templateJson)
        {
            if (CsvTemplateStore.IsCurrentDocument(templateJson))
            {
                // 启动只恢复模板路径，查看或复制计划时才解析模板及其依赖。
                if (includeCsvDetails)
                {
                    template = CsvDocumentJson.Deserialize(templateJson.ToString());
                    dependencies = TemplateDependencies(CsvTemplateDefinition.Parse(template.Designer!), out additionalConfiguration);
                }
            }
            else
                await CsvTemplateStore.ClearObsoletePlanTemplateAsync(path);
        }
        return new(info, condition, path, path, path)
        {
            TemplateDependencies = dependencies,
            StationPlots = plots,
            CsvTemplate = template,
            AdditionalTemplateConfiguration = additionalConfiguration
        };
    }

    private static ModelCopyModule TemplateDependencies(CsvTemplateDefinition definition,
        out ILookup<Guid, PropertyInfo> additionalConfiguration)
    {
        var dependencies = ModelCopyModule.None;
        var additional = new HashSet<(Guid StationId, PropertyInfo Property)>();
        foreach (var key in definition.ReferencedFieldKeys())
        {
            if (!CsvTemplateDefinition.TryReadStationField(key, out var stationId, out var locator, out var member)) continue;
            dependencies |= ModelCopyModule.Stations;
            if (locator != "scalar")
            {
                if (key.StartsWith("condition|", StringComparison.Ordinal)
                    && CsvTemplateConditionMetadata.ConditionCollection(locator) is { } collection)
                {
                    dependencies |= StationModules[collection].Module;
                    continue;
                }

                dependencies |= locator switch
                {
                    _ when IsLivField(locator) => ModelCopyModule.Flow,
                    _ when IsVfField(locator) => ModelCopyModule.Liv,
                    _ => ModelCopyModule.Measurements
                };
                continue;
            }
            if (!key.StartsWith("condition|", StringComparison.Ordinal)) continue;

            // 字段标识可以与 CLR 属性名不同，通过目录取得实际所属的工位配置。
            var property = CsvTemplateConditionMetadata.StationFields.FirstOrDefault(field => field.Key == member)?.Access[0];
            if (property is null) continue;
            if (StationModules.TryGetValue(property.Name, out var owner))
                dependencies |= owner.Module;
            // 整个属性随测量模块复制。Vf 等计量来源只复制指定类别，所以优先匹配上面的归属。
            else if (PointSourceCatalogue.Sources.Any(source => source.SourcePropertyName == property.Name))
                dependencies |= ModelCopyModule.Measurements;
            else
                additional.Add((Guid.Parse(stationId), property));
        }
        additionalConfiguration = additional.ToLookup(entry => entry.StationId, entry => entry.Property);
        return dependencies;
    }

    internal static bool IsVfField(string key) => key.StartsWith(VfPoint.SourceId + "/", StringComparison.Ordinal);

    internal static bool IsLivField(string key) => key.StartsWith(LivScanResult.SourceId + "/", StringComparison.Ordinal);

    private async Task WriteActiveAsync(string fileName)
    {
        var temporary = ActivePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { await File.WriteAllTextAsync(temporary, fileName, new UTF8Encoding(false)); File.Move(temporary, ActivePath, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    /// <summary>复制配置并重建工位及信号身份。</summary>
    private static ProcessCondition CopyCondition(ProcessCondition? source, ModelCopyModule modules,
        Dictionary<Guid, Guid> stationIds, ILookup<Guid, PropertyInfo>? additionalConfiguration)
    {
        var target = new ProcessCondition();
        if (source is null) return target;
        var detached = ConfigurationSnapshot.Capture(source);
        if (modules.HasFlag(ModelCopyModule.CommonTest))
            target.CommonTestSettings = detached.CommonTestSettings;
        if (modules.HasFlag(ModelCopyModule.Run))
        {
            var run = detached.OperationCondition;
            target.OperationCondition.Mode = run.Mode;
            target.OperationCondition.MagazineColumns = run.MagazineColumns;
            target.OperationCondition.SlotsPerColumn = run.SlotsPerColumn;
            target.OperationCondition.MagazineTypes = run.MagazineTypes;
            target.OperationCondition.SelectedMagazineTypeId = run.SelectedMagazineTypeId;
            target.PreflightFlow = detached.PreflightFlow;
            if (detached.ResultColumnLayout?.CommonColumns is { } commonColumns)
                target.ResultColumnLayout = new(commonColumns);
        }
        if (!modules.HasFlag(ModelCopyModule.Stations)) return target;
        foreach (var old in detached.StationConditions)
        {
            var station = new StationCondition
            {
                Id = Guid.NewGuid(),
                Info = new StationInfo { Description = old.Info?.Description, Prefix = old.Info?.Prefix, Index = old.Info?.Index ?? 0,
                    IsEnabled = old.Info?.IsEnabled ?? true,
                    LabelColor = old.Info?.LabelColor ?? StationLabelColors.ForIndex(0),
                    DeviceBindings = modules.HasFlag(ModelCopyModule.Devices) ? old.Info?.DeviceBindings.ToList() ?? new() : new(),
                    SourceAssignments = modules.HasFlag(ModelCopyModule.Devices) ? old.Info?.SourceAssignments.ToList() ?? new() : new() }
            };
            foreach (var (property, module) in StationModules.Values)
                if (modules.HasFlag(module))
                    property.SetValue(station, property.GetValue(old));
            if (modules.HasFlag(ModelCopyModule.Measurements))
                foreach (var sourceDefinition in PointSourceCatalogue.Sources
                    .Where(source => !source.IsComputed)
                    .DistinctBy(source => source.SourcePropertyName ?? source.Id))
                    sourceDefinition.CopyTo(old, station);
            // 未单独提供复制选项的配置只随引用它的工位模板复制。
            if (additionalConfiguration is not null)
                foreach (var property in additionalConfiguration[old.Id])
                {
                    if (property.SetMethod?.IsPublic != true)
                        throw new InvalidDataException($"无法复制 CSV 模板引用的只读工位配置 {property.Name}。");
                    property.SetValue(station, property.GetValue(old));
                }
            if (modules.HasFlag(ModelCopyModule.Grade)) station.Classification = old.Classification;
            if (modules.HasFlag(ModelCopyModule.Qualification)) station.Qualification = old.Qualification;
            if (modules.HasFlag(ModelCopyModule.Flow)) station.FlowConfiguration = old.FlowConfiguration;
            target.StationConditions.Add(station);
            stationIds.Add(old.Id, station.Id);
        }
        // 记录列沿用测点或流程节点 ID，并换成新计划的工位 ID。
        if (modules.HasFlag(ModelCopyModule.Run) && detached.ResultColumnLayout?.StationColumns is { } stationColumns)
        {
            var copyMeasurements = modules.HasFlag(ModelCopyModule.Measurements);
            var copyFlow = modules.HasFlag(ModelCopyModule.Flow);
            var copyLiv = modules.HasFlag(ModelCopyModule.Liv);
            target.ResultColumnLayout = new OperationResultLayout(target.ResultColumnLayout?.CommonColumns,
                stationColumns.Where(pair => stationIds.ContainsKey(pair.Key))
                    .ToDictionary(pair => stationIds[pair.Key], pair =>
                        pair.Value.Where(column => IsLivField(column.Key) ? copyFlow : IsVfField(column.Key) ? copyLiv : copyMeasurements).ToArray())).Normalize();
        }
        // 工位 ID 全部生成后再映射发送目标，复制出来的计划只引用自己的工位。
        if (modules.HasFlag(ModelCopyModule.Flow))
            foreach (var station in target.StationConditions)
            foreach (var node in station.FlowConfiguration?.Nodes ?? Enumerable.Empty<FlowNode>())
            {
                if (node.GetActionId() != Flow.Actions.PublishSignalAction.Id
                    || !node.Parameters.TryGetValue(nameof(Flow.Actions.PublishSignalAction.Target), out var value)
                    || string.IsNullOrWhiteSpace(value)) continue;
                var address = Flow.Runtime.FlowSignalAddress.Parse(value);
                if (stationIds.TryGetValue(address.StationId, out var newId))
                    node.Parameters[nameof(Flow.Actions.PublishSignalAction.Target)] = (address with { StationId = newId }).ToString();
            }
        return target;
    }

}
