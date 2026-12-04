using BarChip.View.Services.Csv;
using BarChip.Flow.Configuration;
using BarChip.Flow.Runtime;
using BarChip.Common.Serialization;
using BarChip.View.Services.Devices;
using BarChip.View.Services.Evaluation;
using BarChip.View.Services.Plots;
using FileOperation;
using BarChip.View.Conditions;
using BarChip.View.Models.Operation;
using System.IO;
using Newtonsoft.Json;

namespace BarChip.View.Store;

public class AppContext
{
    private static readonly Lazy<AppContext> Lazy = new(() => new AppContext("Param", null, true));
    /// <summary>
    /// 共享实例。
    /// </summary>
    public static AppContext Instance => Lazy.Value;

    private Task? _initParam;
    private readonly object _initGate = new();
    private readonly string _parameterPath;
    private readonly Func<Task<ProcessCondition>>? _parameterLoader;
    private readonly List<WeakReference<IModelDraft>> _drafts = new();
    private readonly SemaphoreSlim _conditionSaveGate = new(1, 1);
    private string _savedCondition = "";
    internal int SavedChipsPerBar { get; private set; }
    private HashSet<Guid> _enabledStationIds = [];
    private FlowConfiguration? _savedPreflightFlow;
    private StationPlotConfigurationStore? _stationPlots;
    private Dictionary<Guid, PlotTypeConfigurationService> _plotServices = new();
    private readonly string _plotStorageKey;
    private SourceRangeSynchronizationService? _sourceRanges;
    internal MachineTestSettingsStore MachineTestSettingsStore { get; }
    public DataStorageSettingsStore DataStorage { get; }
    /// <summary>
    /// 参数是否已加载。
    /// </summary>
    internal bool ParametersLoaded { get; private set; }

    /// <summary>正式运行和日常页面都使用最后一次保存的启用状态。</summary>
    public IEnumerable<StationCondition> EnabledStations => Condition?.StationConditions.Where(IsStationEnabled) ?? [];
    internal bool IsStationEnabled(StationCondition station) => _enabledStationIds.Contains(station.Id);
    internal bool IsSavingRunStructure { get; private set; }

    internal ProcessCondition CaptureRuntimeCondition(bool useSavedChipCount = false)
    {
        var snapshot = ConfigurationSnapshot.Capture(Condition!);
        snapshot.ValidateCommonTestSettings();
        // 正式任务按已发布料盒生成的 Bar 执行，试运行可读取公共页正在编辑的颗数。
        if (useSavedChipCount)
            snapshot.OperationCondition.SelectedMagazine.ChipsPerBar = SavedChipsPerBar;
        foreach (var station in snapshot.StationConditions)
            if (station.Info is { } info) info.IsEnabled = IsStationEnabled(station);
        return snapshot;
    }

    private static HashSet<Guid> GetEnabledStationIds(ProcessCondition condition)
        => condition.EnabledStations.Select(station => station.Id).ToHashSet();

    /// <summary>
    /// 是否正在同步源表档位引用。
    /// </summary>
    internal bool IsSynchronizingSourceRanges => _sourceRanges?.IsSynchronizing == true;

    /// <summary>
    /// 绑定硬件访问服务。
    /// </summary>
    /// <param name="hardware">硬件访问服务。</param>
    public void BindHardware(HardwareService hardware)
    {
        if (_sourceRanges is not null && !ReferenceEquals(_sourceRanges.Hardware, hardware))
            throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiTheParameterContextIsAlreadyLinkedToAnotherHardware"));
        _sourceRanges ??= new SourceRangeSynchronizationService(this, hardware);
        _sourceRanges.SynchronizeAll();
    }

    /// <summary>
    /// 同步源表档位引用。
    /// </summary>
    /// <param name="station">工位。</param>
    /// <returns>同步源表档位引用是否成功。</returns>
    internal bool SynchronizeSourceRanges(StationCondition? station) =>
        station is not null && _sourceRanges?.Synchronize(station) == true;

    /// <summary>
    /// 初始化 AppContext 实例。
    /// </summary>
    public AppContext() : this("Param", null, false)
    {
    }

    /// <summary>
    /// 初始化 AppContext 实例。
    /// </summary>
    /// <param name="parameterPath">转换或调用参数路径。</param>
    /// <param name="parameterLoader">异步加载测试参数的回调。</param>
    /// <param name="enableModels">是否允许选择测试型号。</param>
    /// <param name="modelStore">测试型号存储服务。</param>
    internal AppContext(string parameterPath, Func<Task<ProcessCondition>>? parameterLoader = null,
        bool enableModels = false, TestModelStore? modelStore = null)
    {
        _parameterPath = parameterPath;
        _parameterLoader = parameterLoader;
        Models = modelStore ?? (enableModels ? new TestModelStore() : null);
        _plotStorageKey = parameterPath == "Param" ? "PlotTypes" : parameterPath + "-plot-types";
        CsvTemplates = new CsvTemplateStore(parameterPath == "Param" ? "CsvDocumentTemplate.json" : parameterPath + "-csv-template");
        MachineTestSettingsStore = new(parameterPath == "Param" ? "MachineTestSettings.json" : parameterPath + "-machine-test-settings");
        DataStorage = new(parameterPath == "Param" ? "DataStorageSettings.json" : parameterPath + "-data-storage-settings");
    }

    public event EventHandler<StationConfigurationChangedEventArgs>? StationPlotsChanged;

    /// <summary>
    /// 获取指定工位的独立曲线配置服务。
    /// </summary>
    /// <param name="stationId">工位的稳定标识。</param>
    /// <returns>指定工位的独立曲线配置服务。</returns>
    public PlotTypeConfigurationService GetPlotTypes(Guid stationId)
    {
        if (_stationPlots is null || Condition?.StationConditions.Any(s => s.Id == stationId) != true)
            throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiStationIsMissingOrParametersAreNotInitialized"));
        lock (_plotServices)
        {
            if (_plotServices.TryGetValue(stationId, out var existing)) return existing;
            var scope = _stationPlots;
            var service = new PlotTypeConfigurationService(scope.Read(stationId), async library =>
            {
                if (!ReferenceEquals(scope, _stationPlots) || Condition?.StationConditions.Any(s => s.Id == stationId) != true)
                    throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiStationDeletedOrModelChangedCannotSaveChartsFor"));
                await scope.SaveAsync(stationId, library);
            });
            service.Changed += (_, _) => StationPlotsChanged?.Invoke(this, new(stationId));
            _plotServices.Add(stationId, service);
            return service;
        }
    }
    /// <summary>
    /// CSV 模板存储服务。
    /// </summary>
    public CsvTemplateStore CsvTemplates { get; }
    /// <summary>
    /// 读取已保存的硬件条件配置。
    /// </summary>
    /// <returns>各测试型号的名称及已保存测试条件。</returns>
    internal async Task<IReadOnlyList<(string Name,ProcessCondition Condition)>> ReadSavedHardwareConditionsAsync()
    {
        if (Models is not null) return await Models.ReadHardwareConditionsAsync();
        var path = Path.IsPathRooted(_parameterPath) ? _parameterPath : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Pss","Storage",_parameterPath);
        if (!File.Exists(path)) return Array.Empty<(string,ProcessCondition)>();
        var condition = JsonConvert.DeserializeObject<ProcessCondition>(await File.ReadAllTextAsync(path),ConfigurationJson.CreateSettings())
            ?? throw new InvalidDataException(Language.LangService.Instance.GetValue("UiCannotReadParameterFileToCheckHardwareReferences"));
        condition.NormalizeStations(); return new[] { (Language.LangService.Instance.GetValue("UiSavedParameters"),condition) };
    }
    /// <summary>
    /// 可选测试型号。
    /// </summary>
    public TestModelStore? Models { get; }
    /// <summary>
    /// 当前测试型号。
    /// </summary>
    public TestModelInfo? ActiveModel { get; private set; }
    /// <summary>
    /// 型号切换的版本号。
    /// </summary>
    public long ModelGeneration { get; private set; }

    /// <summary>
    /// 测试条件。
    /// </summary>
    public ProcessCondition? Condition { get; set; }

    /// <summary>
    /// 初始化参数
    /// </summary>
    public Task InitParam
    {
        get
        {
            lock (_initGate) return _initParam ??= Task.Run(LoadParametersAsync);
        }
    }

    /// <summary>
    /// 重新尝试加载型号和测试参数。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    public Task RetryInitializationAsync()
    {
        lock (_initGate)
        {
            if (_initParam?.IsFaulted == true) _initParam = null;
            return _initParam ??= Task.Run(LoadParametersAsync);
        }
    }

    /// <summary>
    /// 加载配置参数。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    private async Task LoadParametersAsync()
    {
        // Tests that supply a private parameter key keep the existing single-file behavior.
        ProcessCondition? condition;
        if (Models is not null)
        {
            var package = await Models.InitializeAsync();
            _stationPlots = package.StationPlots;
            await CsvTemplates.SetScopeAsync(package.CsvTemplatePath);
            ActiveModel = package.Info;
            condition = package.Condition;
        }
        else condition = Condition ?? (_parameterLoader is not null ? await _parameterLoader() :
            await LocalStorage.Instance.GetAsync(_parameterPath, () => new ProcessCondition()));
        condition!.NormalizeStations();
        Condition = condition;
        if (_stationPlots is null)
        {
            var plots = new StationPlotConfigurationStore(_plotStorageKey);
            await plots.InitializeAsync(condition.StationConditions.Select(s => s.Id));
            _stationPlots = plots;
        }
        _savedCondition = Fingerprint(condition);
        SavedChipsPerBar = condition.OperationCondition.SelectedMagazine.ChipsPerBar;
        _enabledStationIds = GetEnabledStationIds(condition);
        _savedPreflightFlow = condition.PreflightFlow.Clone();
        ParametersLoaded = true;
        if (_sourceRanges is not null) await _sourceRanges.SynchronizeAsync();
        ParametersInitialized?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler<EventArgs>? ParametersInitialized;

    public event EventHandler<StationRemovedEventArgs>? StationRemoved;

    public event EventHandler<StationConfigurationChangedEventArgs>? StationConfigurationChanged;
    public event EventHandler<EventArgs>? PreflightConfigurationChanged;
    public event EventHandler<EventArgs>? StationParticipationChanged;
    public event EventHandler<EventArgs>? CommonTestSettingsChanged;
    public event EventHandler<EventArgs>? SavedChipsPerBarChanged;

    internal void NotifyCommonTestSettingsChanged() => CommonTestSettingsChanged?.Invoke(this, EventArgs.Empty);
    public event EventHandler<ActiveModelChangedEventArgs>? ActiveModelChanged;

    /// <summary>
    /// 测试条件是否存在未保存修改。
    /// </summary>
    public bool HasUnsavedCondition => Condition is not null && Fingerprint(Condition) != _savedCondition;
    internal bool HasUnsavedPreflight => Condition is { } condition && _savedPreflightFlow is { } saved
        && JsonConvert.SerializeObject(condition.PreflightFlow) != JsonConvert.SerializeObject(saved);
    /// <summary>
    /// 当前型号是否存在未保存修改。
    /// </summary>
    public bool HasUnsavedModelChanges => HasUnsavedCondition || LiveDrafts().Any(draft => draft.HasUnsavedChanges);

    /// <summary>
    /// 注册型号编辑草稿。
    /// </summary>
    /// <param name="draft">未保存的编辑草稿。</param>
    public void RegisterModelDraft(IModelDraft draft)
    {
        lock (_drafts) _drafts.Add(new(draft));
    }

    /// <summary>
    /// 枚举仍然存活的型号草稿参与者。
    /// </summary>
    /// <returns>仍然存活的型号草稿参与者集合。</returns>
    private IModelDraft[] LiveDrafts()
    {
        lock (_drafts)
        {
            _drafts.RemoveAll(reference => !reference.TryGetTarget(out _));
            return _drafts.Select(reference => reference.TryGetTarget(out var draft) ? draft : null)
                .OfType<IModelDraft>().ToArray();
        }
    }

    /// <summary>
    /// 保存当前型号的全部未提交修改。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task SaveUnsavedModelChangesAsync()
    {
        if (HasUnsavedCondition && !await SaveAsync()) throw new IOException(Language.LangService.Instance.GetValue("UiFailedToSaveParametersForTheCurrentModel"));
        await SavePendingModelDraftsAsync();
    }

    /// <summary>
    /// 保存当前型号各页面尚未提交的草稿。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task SavePendingModelDraftsAsync(bool includePlanConfiguration = true)
    {
        foreach (var draft in LiveDrafts().Where(draft => includePlanConfiguration || draft is not IPlanConfigurationDraft))
            if (draft.HasUnsavedChanges) await draft.SavePendingAsync();
    }

    /// <summary>
    /// 完成草稿处理后切换当前测试型号。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task SwitchModelAsync(Guid id)
    {
        if (Models is null) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiTheTestModelLibraryIsNotEnabledInThis"));
        await InitParam;
        if (ActiveModel?.Id == id) return;
        var previousCondition = Condition;
        var previousGeneration = ModelGeneration;
        var previousSavedCondition = _savedCondition;
        var previousSavedChipsPerBar = SavedChipsPerBar;
        var previousEnabledStations = _enabledStationIds;
        var previousPreflightFlow = _savedPreflightFlow;
        var previousPlots = _stationPlots;
        var previousServices = _plotServices;
        var checkpoints = LiveDrafts().OfType<IModelDraftCheckpoint>().Select(d => (Draft: d, State: d.CaptureDraft())).ToArray();
        var previous = await Models.LoadAsync(ActiveModel!.Id);
        var target = await Models.LoadAsync(id); // No live state changes before all target files validate.
        try
        {
            _stationPlots = target.StationPlots;
            _plotServices = new();
            await CsvTemplates.SetScopeAsync(target.CsvTemplatePath);
            await Models.ActivateAsync(id);
            Condition = target.Condition;
            ActiveModel = target.Info;
            _savedCondition = Fingerprint(target.Condition);
            SavedChipsPerBar = target.Condition.OperationCondition.SelectedMagazine.ChipsPerBar;
            _enabledStationIds = GetEnabledStationIds(target.Condition);
            _savedPreflightFlow = target.Condition.PreflightFlow.Clone();
            ModelGeneration++;
            if (_sourceRanges is not null) await _sourceRanges.SynchronizeAsync();
            foreach (var draft in LiveDrafts()) await draft.ReloadForModelAsync();
            ActiveModelChanged?.Invoke(this, new(previous.Info, target.Info, ModelGeneration));
        }
        catch
        {
            _stationPlots = previousPlots;
            _plotServices = previousServices;
            await CsvTemplates.SetScopeAsync(previous.CsvTemplatePath);
            await Models.ActivateAsync(previous.Info.Id);
            Condition = previousCondition;
            ActiveModel = previous.Info;
            ModelGeneration = previousGeneration;
            _savedCondition = previousSavedCondition;
            SavedChipsPerBar = previousSavedChipsPerBar;
            _enabledStationIds = previousEnabledStations;
            _savedPreflightFlow = previousPreflightFlow;
            foreach (var checkpoint in checkpoints) checkpoint.Draft.RestoreDraft(checkpoint.State);
            throw;
        }
    }

    /// <summary>
    /// 生成配置比较使用的稳定内容指纹。
    /// </summary>
    /// <param name="condition">测试条件。</param>
    /// <returns>用于比较配置内容是否相同的指纹文本。</returns>
    private static string Fingerprint(ProcessCondition condition) => JsonConvert.SerializeObject(
        new { condition.OperationCondition, condition.CommonTestSettings, condition.StationConditions },
        ConfigurationJson.CreateSettings());

    internal void NotifyPreflightConfigurationChanged()
        => PreflightConfigurationChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>生产运行使用最近一次成功保存的预检图。</summary>
    internal FlowConfiguration CaptureSavedPreflight()
        => (_savedPreflightFlow ?? throw new InvalidOperationException("总流程配置尚未加载。")).Clone();

    /// <summary>仅提交校验过的预检快照，成功后更新正式启动使用的版本。</summary>
    internal async Task SavePreflightAsync(ProcessCondition owner, FlowConfiguration snapshot)
    {
        await _conditionSaveGate.WaitAsync();
        try
        {
            if (!ReferenceEquals(Condition, owner))
                throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiPreflightPlanChanged"));

            if (Models is not null && ActiveModel is { } model)
                await Models.SavePreflightAsync(model.Id, snapshot);
            else
            {
                var settings = ConfigurationJson.CreateSettings();
                // 独立参数文件也只提交本次预检修改，其余配置取上一次保存的内容。
                var saved = JsonConvert.DeserializeObject<ProcessCondition>(_savedCondition, settings)!;
                saved.PreflightFlow = snapshot;
                saved.ResultColumnLayout = owner.ResultColumnLayout;
                if (!await LocalStorage.Instance.WriteAsync(_parameterPath, saved))
                    throw new IOException(Language.LangService.Instance.GetValue("UiSaveFailedCheckFileAccessChangesAreRetainedIn"));
            }

            if (ReferenceEquals(Condition, owner))
            {
                _savedPreflightFlow = snapshot;
                NotifyPreflightConfigurationChanged();
            }
        }
        finally { _conditionSaveGate.Release(); }
    }

    /// <summary>独立保存记录区布局，避免把其它页面尚未保存的测试参数一起提交。</summary>
    internal async Task SaveResultColumnsAsync(ProcessCondition owner, OperationResultLayout? layout)
    {
        await _conditionSaveGate.WaitAsync();
        try
        {
            if (!ReferenceEquals(Condition, owner))
                throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiOperationResultPlanChanged"));

            if (Models is not null && ActiveModel is { } model)
                await Models.SaveResultColumnsAsync(model.Id, layout);
            else
            {
                var saved = JsonConvert.DeserializeObject<ProcessCondition>(_savedCondition, ConfigurationJson.CreateSettings())!;
                saved.PreflightFlow = CaptureSavedPreflight();
                saved.ResultColumnLayout = layout;
                if (!await LocalStorage.Instance.WriteAsync(_parameterPath, saved))
                    throw new IOException(Language.LangService.Instance.GetValue("UiSaveFailedCheckFileAccessChangesAreRetainedIn2"));
            }

            // 内存只提交已经写盘的布局，失败时继续显示上次的配置。
            owner.ResultColumnLayout = layout;
        }
        finally { _conditionSaveGate.Release(); }
    }

    /// <summary>
    /// 通知更新工位配置变更。
    /// </summary>
    /// <param name="stationId">工位的稳定标识。</param>
    public void NotifyStationConfigurationChanged(Guid stationId)
    {
        if (IsSynchronizingSourceRanges) return;
        if (Condition?.StationConditions.FirstOrDefault(station => station.Id == stationId) is { } station)
        {
            SynchronizeSourceRanges(station);
            StationConfigurationChanged?.Invoke(this, new StationConfigurationChangedEventArgs(stationId));
        }
    }

    /// <summary>
    /// 移除工位。
    /// </summary>
    /// <param name="station">工位。</param>
    /// <returns>移除工位是否成功。</returns>
    public bool RemoveStation(StationCondition station)
    {
        if (Condition?.StationConditions.Remove(station) != true)
            return false;
        lock (_plotServices) _plotServices.Remove(station.Id);
        StationRemoved?.Invoke(this, new StationRemovedEventArgs(station.Id));
        return true;
    }


    /// <summary>
    /// 统一保存参数
    /// </summary>
    /// <returns>统一保存参数是否成功。</returns>
    public async Task<bool> SaveAsync()
    {
        await InitParam;
        await _conditionSaveGate.WaitAsync();
        try { return await SaveStationConditionsAsync(); }
        finally { _conditionSaveGate.Release(); }
    }

    private async Task<bool> SaveStationConditionsAsync()
    {
        var condition = Condition!;
        PrepareConditionDrafts();
        if (_sourceRanges is not null) await _sourceRanges.SynchronizeAsync();
        if (!ReferenceEquals(Condition, condition)) return false;
        condition.ValidateCommonTestSettings();
        foreach (var station in condition.EnabledStations)
        {
            station.ValidateConditionCollections();
            var lang = Language.LangService.Instance;
            var name = station.Info?.Description ?? lang.GetValue("CsvTemplateStation");
            foreach (var (liv, index) in station.LivConditions.Select((item, position) => (item, position + 1)))
                if (!liv.EaBias.IsValid || !liv.SoaBias.IsValid)
                    throw new InvalidOperationException($"{name} · LIV {index} · {lang.GetValue("TestBiasInvalid")}");
            foreach (var (ea, index) in station.EaConditions.Select((item, position) => (item, position + 1)))
            {
                if (!ea.SoaBias.IsValid)
                    throw new InvalidOperationException($"{name} · EA {index} · {lang.GetValue("TestBiasInvalid")}");
                ea.ValidatePoints();
            }
            station.SpectralCondition?.ValidateWavelengthDifferenceRules();
            if (station.DivergenceCondition.GetValidationErrors().FirstOrDefault().MessageKey is { } divergenceError)
            {
                var language = Language.LangService.Instance;
                var stationName = station.Info?.Description ?? language.GetValue("CsvTemplateStation");
                throw new InvalidOperationException($"{stationName} · {language.GetValue("TsvMenuDivergence")} · {language.GetValue(divergenceError)}");
            }
            foreach (var (soa, index) in station.SoaConditions.Select((item, position) => (item, position + 1)))
                if (soa.GetValidationError() is { } soaError)
                    throw new InvalidOperationException($"{name} · SOA {index} · {lang.GetValue(soaError)}");
            if (station.IrVrCondition.GetValidationError() is { } irVrError)
            {
                var language = Language.LangService.Instance;
                var message = language.GetValue($"IrVr{irVrError}");
                var stationName = station.Info?.Description ?? language.GetValue("CsvTemplateStation");
                throw new InvalidOperationException($"{stationName} · {message}");
            }
            if (!(station.TemperatureCalibration ??= new()).IsValid)
                throw new InvalidOperationException(Language.LangService.Instance.Format("Ui0TemperatureCalibrationSettingsAreInvalid", station.Info?.Description));
            var temperatureError = (station.TemperatureCondition ??= new()).GetValidationError(station.TemperatureDisplaySettings ??= new());
            if (temperatureError is not null)
                throw new InvalidOperationException(Language.LangService.Instance.Format("Ui0TemperatureSettingsAreIncomplete1", station.Info?.Description ?? Language.LangService.Instance.GetValue("CsvTemplateStation"), temperatureError));
            var errors = ClassificationService.Validate(station);
            if (errors.Count > 0)
                throw new InvalidOperationException(Language.LangService.Instance.Format("Ui0BinningConfigurationIsIncomplete1", station.Info?.Description ?? Language.LangService.Instance.GetValue("CsvTemplateStation"), errors[0]));
            var qualificationErrors = QualificationService.Validate(station);
            if (qualificationErrors.Count > 0)
                throw new InvalidOperationException(Language.LangService.Instance.Format("Ui0PassCriteriaAreIncomplete1", station.Info?.Description ?? Language.LangService.Instance.GetValue("CsvTemplateStation"), qualificationErrors[0]));
        }
        // 指纹必须对应实际写入的快照，等待磁盘期间的新编辑仍保持未保存。
        var snapshot = ConfigurationSnapshot.Capture(condition);
        snapshot.PreflightFlow = CaptureSavedPreflight();
        var fingerprint = Fingerprint(snapshot);
        var modelId = ActiveModel?.Id;
        var enabled = GetEnabledStationIds(snapshot);
        var participationChanged = !_enabledStationIds.SetEquals(enabled);
        var magazine = snapshot.OperationCondition.SelectedMagazine;
        magazine.Validate();
        var chipCountChanged = magazine.ChipsPerBar != SavedChipsPerBar;
        if ((participationChanged || chipCountChanged) && RunCoordinator.Shared.HasActiveRuns)
            throw new InvalidOperationException(Language.LangService.Instance.GetValue(
                chipCountChanged ? "CommonTestChipCountDuringRun" : "UiStopRunsToChangeStationParticipation"));

        IsSavingRunStructure = participationChanged || chipCountChanged;
        try
        {
            var saved = Models is not null && modelId is not null
                ? await SaveModelConditionAsync(modelId.Value, snapshot) : await LocalStorage.Instance.WriteAsync(_parameterPath, snapshot);
            if (saved && ReferenceEquals(Condition, condition))
            {
                _savedCondition = fingerprint;
                SavedChipsPerBar = magazine.ChipsPerBar;
                if (participationChanged)
                {
                    _enabledStationIds = enabled;
                    StationParticipationChanged?.Invoke(this, EventArgs.Empty);
                }
                if (chipCountChanged) SavedChipsPerBarChanged?.Invoke(this, EventArgs.Empty);
            }
            return saved;
        }
        finally { IsSavingRunStructure = false; }
    }

    /// <summary>先校验并合入页面草稿，再序列化工位参数，避免保存旧值或无效输入。</summary>
    internal void PrepareConditionDrafts()
    {
        foreach (var draft in LiveDrafts().OfType<IConditionDraft>()) draft.PrepareSave();
    }

    /// <summary>
    /// 保存型号条件配置。
    /// </summary>
    /// <returns>保存型号条件配置是否成功。</returns>
    private async Task<bool> SaveModelConditionAsync(Guid modelId, ProcessCondition snapshot)
    {
        try { await Models!.SaveConditionAsync(modelId, snapshot, preservePreflight: true); return true; }
        catch (IOException) { return false; }
    }
}

public interface IConditionDraft : IModelDraft
{
    void PrepareSave();
}

/// <summary>由计划配置编辑器单独提交，切换计划时参与统一的草稿处理。</summary>
public interface IPlanConfigurationDraft : IModelDraft { }

public interface IModelDraft
{
    /// <summary>
    /// 是否存在未保存修改。
    /// </summary>
    bool HasUnsavedChanges { get; }
    /// <summary>
    /// 保存当前作用域内尚未提交的编辑草稿。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    Task SavePendingAsync();
    /// <summary>
    /// 在型号切换后重新加载该型号的配置。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    Task ReloadForModelAsync();
}

/// <summary>
/// 提供型号切换失败后恢复编辑草稿所需的快照。
/// </summary>
public interface IModelDraftCheckpoint
{
    /// <summary>
    /// 捕获当前页面尚未保存的编辑状态。
    /// </summary>
    /// <returns>可用于恢复当前编辑状态的草稿快照。</returns>
    object CaptureDraft();
    /// <summary>
    /// 恢复此前捕获的编辑状态。
    /// </summary>
    /// <param name="checkpoint">此前捕获的草稿快照。</param>
    void RestoreDraft(object checkpoint);
}

/// <summary>
/// 初始化 ActiveModelChangedEventArgs 实例。
/// </summary>
/// <param name="previous">上一个对象或状态。</param>
/// <param name="current">当前实例。</param>
/// <param name="generation">用于识别异步更新是否过期的版本号。</param>
public sealed class ActiveModelChangedEventArgs(TestModelInfo previous, TestModelInfo current, long generation) : EventArgs
{
    /// <summary>
    /// 上一个对象或状态。
    /// </summary>
    public TestModelInfo Previous { get; } = previous;
    /// <summary>
    /// 切换后的测试型号。
    /// </summary>
    public TestModelInfo Current { get; } = current;
    /// <summary>
    /// 用于识别异步更新是否过期的版本号。
    /// </summary>
    public long Generation { get; } = generation;
}

/// <summary>
/// 初始化 StationRemovedEventArgs 实例。
/// </summary>
/// <param name="stationId">工位的稳定标识。</param>
public sealed class StationRemovedEventArgs(Guid stationId) : EventArgs
{
    /// <summary>
    /// 工位的稳定标识。
    /// </summary>
    public Guid StationId { get; } = stationId;
}

/// <summary>
/// 初始化 StationConfigurationChangedEventArgs 实例。
/// </summary>
/// <param name="stationId">工位的稳定标识。</param>
public sealed class StationConfigurationChangedEventArgs(Guid stationId) : EventArgs
{
    /// <summary>
    /// 工位的稳定标识。
    /// </summary>
    public Guid StationId { get; } = stationId;
}
