using BarChip.Common.Serialization;
using BarChip.Flow.Configuration;
using BarChip.View.Services.Csv;
using BarChip.View.Services.Plots;
using BarChip.Common.Models;
using System.IO;
using System.Text;
using BarChip.View.Conditions;
using BarChip.View.Models;
using Newtonsoft.Json;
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

public sealed class TestModelInfo
{
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public Guid Id { get; set; }
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name { get; set; } = "";
    /// <summary>
    /// 测试型号编码。
    /// </summary>
    public string Code { get; set; } = "";
    /// <summary>
    /// 最近修改时间。
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// 测试型号的信息、条件和独立存储路径。
/// </summary>
/// <param name="Info">描述信息。</param>
/// <param name="Condition">测试条件。</param>
/// <param name="ParameterPath">转换或调用参数路径。</param>
/// <param name="PlotPath">ScottPlot 图表对象路径。</param>
/// <param name="CsvTemplatePath">CSV 模板文件路径。</param>
public sealed record TestModelPackage(TestModelInfo Info, ProcessCondition Condition,
    string ParameterPath, string PlotPath, string CsvTemplatePath = "")
{
    /// <summary>
    /// 复制模板所需的配置模块。
    /// </summary>
    public ModelCopyModule TemplateDependencies { get; init; }
    /// <summary>
    /// 按工位隔离的曲线配置存储。
    /// </summary>
    public StationPlotConfigurationStore StationPlots { get; init; } = null!;
}

internal sealed class TestModelIndex
{
    /// <summary>
    /// 数据或组件版本。
    /// </summary>
    public int Version { get; set; } = 1;
    /// <summary>
    /// 当前活动状态标识。
    /// </summary>
    public Guid ActiveId { get; set; }
    /// <summary>
    /// 可选测试型号。
    /// </summary>
    public List<TestModelInfo> Models { get; set; } = new();
}

/// <summary>
/// 管理测试型号的文件配置、复制、迁移和激活状态。
/// </summary>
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

    /// <summary>
    /// 初始化 TestModelStore 实例。
    /// </summary>
    /// <param name="root">遍历或存储使用的根对象。</param>
    /// <param name="legacyRoot">旧版配置目录。</param>
    public TestModelStore(string? root = null, string? legacyRoot = null)
    {
        var storage = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pss", "Storage");
        _root = root ?? Path.Combine(storage, "TestModels");
        _legacyRoot = legacyRoot ?? storage;
    }

    /// <summary>
    /// 从零开始的索引路径。
    /// </summary>
    private string IndexPath => Path.Combine(_root, "index.json");
    /// <summary>
    /// 获取指定型号的存储目录。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>指定型号的存储目录。</returns>
    private string Folder(Guid id) => Path.Combine(_root, "models", id.ToString("N"));
    /// <summary>
    /// 获取指定型号的测试参数文件路径。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>指定型号的测试参数文件路径。</returns>
    private string Param(Guid id) => Path.Combine(Folder(id), "Param.json");
    /// <summary>
    /// 获取指定型号的曲线配置存储键。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>指定型号的曲线配置存储键。</returns>
    private string Plots(Guid id) => Path.Combine(Folder(id), "PlotTypes.json");
    /// <summary>
    /// 获取指定型号的 CSV 模板文件路径。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>指定型号的 CSV 模板文件路径。</returns>
    private string CsvTemplate(Guid id) => Path.Combine(Folder(id), "CsvDocumentTemplate.json");

    /// <summary>
    /// 异步加载配置并初始化当前对象。
    /// </summary>
    /// <returns>异步返回包含型号信息、条件及文件位置的配置包。</returns>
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
                        ?? throw new InvalidDataException(Language.LangService.Instance.GetValue("UiTestModelIndexIsEmpty"));
                    ValidateIndex(_index);
                }
                else await MigrateLegacyAsync();
            }
            return await LoadUnlockedAsync(_index!.ActiveId);
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// 读取已保存的测试型号列表。
    /// </summary>
    /// <returns>异步返回的型号基本信息集合。</returns>
    public async Task<IReadOnlyList<TestModelInfo>> ListAsync()
    {
        await InitializeAsync();
        await _gate.WaitAsync();
        try { return _index!.Models.Select(CloneInfo).ToArray(); }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// 异步加载持久化配置。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>异步返回包含型号信息、条件及文件位置的配置包。</returns>
    public async Task<TestModelPackage> LoadAsync(Guid id)
    {
        await InitializeAsync();
        await _gate.WaitAsync();
        try { return await LoadUnlockedAsync(id); }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// 只读硬件引用扫描，不加载图表/CSV，不激活型号、不修改文件。
    /// </summary>
    /// <returns>各测试型号的名称及已保存测试条件。</returns>
    public async Task<IReadOnlyList<(string Name, ProcessCondition Condition)>> ReadHardwareConditionsAsync()
    {
        if (_index is null) await InitializeAsync();
        await _gate.WaitAsync();
        try
        {
            var result = new List<(string,ProcessCondition)>();
            foreach (var model in _index!.Models)
            {
                var condition = JsonConvert.DeserializeObject<ProcessCondition>(await File.ReadAllTextAsync(Param(model.Id)),JsonSettings)
                    ?? throw new InvalidDataException(Language.LangService.Instance.Format("UiTheParameterFileForModel0IsEmptyHardware", model.Name));
                condition.NormalizeStations(); result.Add((model.Name,condition));
            }
            return result;
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// 保存当前激活型号的索引并加载其配置。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>异步返回包含型号信息、条件及文件位置的配置包。</returns>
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

    /// <summary>
    /// 创建测试型号，并按所选模块复制来源型号的配置。
    /// </summary>
    /// <param name="name">名称。</param>
    /// <param name="code">测试型号编码。</param>
    /// <param name="sourceId">可选的来源型号标识；为空时创建空白型号。</param>
    /// <param name="modules">参与型号复制的配置模块。</param>
    /// <returns>异步返回包含型号信息、条件及文件位置的配置包。</returns>
    public async Task<TestModelPackage> CreateAsync(string name, string code, Guid? sourceId, ModelCopyModule modules)
    {
        await InitializeAsync();
        await _gate.WaitAsync();
        Guid id = Guid.NewGuid();
        var registered = false;
        try
        {
            name = name.Trim(); code = code.Trim();
            if (name.Length is < 1 or > 48) throw new ArgumentException(Language.LangService.Instance.GetValue("UiModelNameMustContain148Characters"));
            if (code.Length is < 1 or > 32 || !System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Za-z0-9][A-Za-z0-9_-]*$"))
                throw new ArgumentException(Language.LangService.Instance.GetValue("UiModelCodeMustStartWithALetterOrNumber"));
            if (_index!.Models.Any(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || m.Code.Equals(code, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException(Language.LangService.Instance.GetValue("UiModelNameOrCodeAlreadyExists"));
            if (sourceId is null && modules != ModelCopyModule.None) throw new ArgumentException(Language.LangService.Instance.GetValue("UiBlankCreationCannotCopyParameters"));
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
            Directory.CreateDirectory(Folder(id));
            await WriteJsonAtomicAsync(Param(id), condition);
            if (source is not null && modules.HasFlag(ModelCopyModule.Plots))
            {
                var plots = new StationPlotConfigurationStore(Plots(id));
                await plots.InitializeAsync(stationIds.Values);
                foreach (var pair in stationIds) await plots.SaveAsync(pair.Value, source.StationPlots.Read(pair.Key));
            }
            if (source is not null && modules.HasFlag(ModelCopyModule.TemplateCsv))
            {
                var template = await new CsvTemplateStore(source.CsvTemplatePath).LoadSavedAsync()
                    ?? throw new InvalidDataException(Language.LangService.Instance.GetValue("UiTheSourceModelHasNoTemplateExportConfiguration"));
                foreach (var binding in template.Columns.Select(c => c.Value).Where(v => v.Source == CsvValueSource.Test))
                {
                    if (!Guid.TryParse(binding.TestKey, out var oldId) || !stationIds.TryGetValue(oldId, out var newId))
                        throw new InvalidDataException(Language.LangService.Instance.GetValue("UiAReferencedStationNoLongerExistsRepairTheSource"));
                    // 测量配置随型号复制且保留 PointId；历史绑定留待模板页处理。
                    binding.TestKey = newId.ToString("D");
                }
                if (template.Designer is { } editor)
                {
                    var definition = CsvTemplateDefinition.Parse(editor);
                    // 复制只重映射身份，保留历史字段、表头和列顺序；不按当前模型重新编译。
                    definition.Remap(stationIds); template.Designer = definition.Json();
                }
                await new CsvTemplateStore(CsvTemplate(id)).SaveCopyAsync(template);
            }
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

    /// <summary>
    /// 删除当前选中的条目。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task DeleteAsync(Guid id)
    {
        await InitializeAsync();
        await _gate.WaitAsync();
        try
        {
            if (_index!.ActiveId == id) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiSwitchToAnotherModelBeforeDeletingTheCurrentOne"));
            if (_index.Models.Count <= 1) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiKeepAtLeastOneTestModel"));
            if (_index.Models.All(m => m.Id != id)) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiModelDoesNotExist"));
            var next = CloneIndex(_index);
            next.Models.RemoveAll(m => m.Id == id);
            await WriteJsonAtomicAsync(IndexPath, next);
            _index = next;
            if (Directory.Exists(Folder(id))) Directory.Delete(Folder(id), true);
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// 保存测试条件。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <param name="condition">测试条件。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task SaveConditionAsync(Guid id, ProcessCondition condition)
    {
        var snapshot = JsonConvert.SerializeObject(condition, JsonSettings);
        await InitializeAsync();
        await _gate.WaitAsync();
        try
        {
            if (_index!.Models.All(m => m.Id != id)) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiModelDoesNotExist"));
            await WriteTextAtomicAsync(Param(id), snapshot);
            var next = CloneIndex(_index);
            next.Models.Single(m => m.Id == id).UpdatedAt = DateTimeOffset.UtcNow;
            await WriteJsonAtomicAsync(IndexPath, next);
            _index = next;
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// 获取复制型号时可选择的配置模块。
    /// </summary>
    /// <param name="package">测试型号配置包。</param>
    /// <returns>当前型号可复制的配置模块标志。</returns>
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
        if (File.Exists(package.CsvTemplatePath)) modules |= ModelCopyModule.TemplateCsv;
        return modules;
    }

    /// <summary>
    /// 将旧版公共配置迁移为首个测试型号。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    private async Task MigrateLegacyAsync()
    {
        var info = new TestModelInfo { Id = Guid.NewGuid(), Name = Language.LangService.Instance.GetValue("UiDefaultModel"), Code = "DEFAULT", UpdatedAt = DateTimeOffset.UtcNow };
        Directory.CreateDirectory(Folder(info.Id));
        var oldParam = Path.Combine(_legacyRoot, "Param");
        var oldPlots = Path.Combine(_legacyRoot, "PlotTypes");
        if (File.Exists(oldParam)) File.Copy(oldParam, Param(info.Id), true);
        else await WriteJsonAtomicAsync(Param(info.Id), new ProcessCondition());
        if (File.Exists(oldPlots)) File.Copy(oldPlots, Plots(info.Id), true);
        var candidate = new TestModelIndex { ActiveId = info.Id, Models = new() { info } };
        _index = candidate;
        try { await LoadUnlockedAsync(info.Id); await WriteJsonAtomicAsync(IndexPath, candidate); }
        catch { _index = null; throw; }
    }

    /// <summary>
    /// 在已持有存储锁的情况下加载指定型号。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>异步返回包含型号信息、条件及文件位置的配置包。</returns>
    private async Task<TestModelPackage> LoadUnlockedAsync(Guid id)
    {
        var info = _index!.Models.FirstOrDefault(m => m.Id == id)
            ?? throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiModelDoesNotExist"));
        if (!File.Exists(Param(id))) throw new InvalidDataException(Language.LangService.Instance.Format("UiTheParameterFileForModel0DoesNotExist", info.Name));
        var condition = JsonConvert.DeserializeObject<ProcessCondition>(await File.ReadAllTextAsync(Param(id)), JsonSettings)
            ?? throw new InvalidDataException(Language.LangService.Instance.Format("UiTheParameterFileForModel0IsEmpty", info.Name));
        var needsStationIds = condition.StationConditions?.Any(s => s.Id == Guid.Empty) == true;
        condition.NormalizeStations();
        if (needsStationIds) await WriteJsonAtomicAsync(Param(id), condition);
        var plots = new StationPlotConfigurationStore(Plots(id));
        await plots.InitializeAsync(condition.StationConditions.Select(s => s.Id));
        var template = await new CsvTemplateStore(CsvTemplate(id)).LoadSavedAsync();
        var bindings = template?.Columns.Select(c => c.Value).Where(v => v.Source == CsvValueSource.Test).ToArray() ?? [];
        var dependencies = bindings.Length == 0 ? ModelCopyModule.None : ModelCopyModule.Stations;
        if (bindings.Any(b => !string.IsNullOrEmpty(b.CollectionPath))) dependencies |= ModelCopyModule.Measurements;
        // 启动只读取模板的工位依赖，不解析 Designer 或检查当前结果模型的属性。
        if (template?.Designer?["stations"] is Newtonsoft.Json.Linq.JArray { Count: > 0 }) dependencies |= ModelCopyModule.Stations | ModelCopyModule.Measurements;
        return new(CloneInfo(info), condition, Param(id), Plots(id), CsvTemplate(id)) { TemplateDependencies = dependencies, StationPlots = plots };
    }

    /// <summary>
    /// 复制所选配置模块并重建工位和测量点标识。
    /// </summary>
    /// <param name="source">数据来源。</param>
    /// <param name="modules">参与型号复制的配置模块。</param>
    /// <param name="stationIds">工位标识集合。</param>
    /// <returns>按所选模块复制并重建标识的测试条件。</returns>
    private static ProcessCondition CopyCondition(ProcessCondition? source, ModelCopyModule modules, Dictionary<Guid, Guid> stationIds)
    {
        var target = new ProcessCondition();
        if (source is null) return target;
        var detached = ConfigurationSnapshot.Capture(source);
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
        // 工位 ID 全部生成后再映射发送目标，复制出来的型号只引用自己的工位。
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

    /// <summary>
    /// 验证从零开始的索引。
    /// </summary>
    /// <param name="index">从零开始的索引。</param>
    private static void ValidateIndex(TestModelIndex index)
    {
        if (index.Version != 1 || index.Models.Count == 0 || index.Models.All(m => m.Id != index.ActiveId) ||
            index.Models.Any(m => m.Id == Guid.Empty || string.IsNullOrWhiteSpace(m.Name) || string.IsNullOrWhiteSpace(m.Code)) ||
            index.Models.Select(m => m.Id).Distinct().Count() != index.Models.Count ||
            index.Models.Select(m => m.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != index.Models.Count ||
            index.Models.Select(m => m.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count() != index.Models.Count)
            throw new InvalidDataException(Language.LangService.Instance.GetValue("UiInvalidTestModelIndex"));
    }

    /// <summary>
    /// 复制测试型号的基本信息。
    /// </summary>
    /// <param name="info">描述信息。</param>
    /// <returns>型号基本信息。</returns>
    private static TestModelInfo CloneInfo(TestModelInfo info) => new() { Id = info.Id, Name = info.Name, Code = info.Code, UpdatedAt = info.UpdatedAt };
    /// <summary>
    /// 复制从零开始的索引。
    /// </summary>
    /// <param name="index">从零开始的索引。</param>
    /// <returns>复制后的型号索引。</returns>
    private static TestModelIndex CloneIndex(TestModelIndex index) => new() { Version = index.Version, ActiveId = index.ActiveId, Models = index.Models.Select(CloneInfo).ToList() };
    /// <summary>
    /// 先写临时文件，再替换目标 JSON 配置文件。
    /// </summary>
    /// <param name="path">属性访问路径。</param>
    /// <param name="value">待处理的值。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    private static Task WriteJsonAtomicAsync(string path, object value) => WriteTextAtomicAsync(path, JsonConvert.SerializeObject(value, JsonSettings));
    /// <summary>
    /// 先写临时文件，再替换目标文本文件。
    /// </summary>
    /// <param name="path">属性访问路径。</param>
    /// <param name="text">文本内容。</param>
    /// <returns>表示异步操作完成的任务。</returns>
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
