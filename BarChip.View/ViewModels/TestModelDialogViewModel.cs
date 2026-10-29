using System.Collections.ObjectModel;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Windows.Data;
using BarChip.View.Store;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>
/// 初始化 TestModelListItem 实例。
/// </summary>
/// <param name="info">描述信息。</param>
/// <param name="stationCount">工位数量。</param>
/// <param name="available">来源型号已保存且可以复制的配置模块。</param>
/// <param name="isCurrent">是否为当前激活的测试型号。</param>
/// <param name="templateDependencies">参与型号复制的配置模块。</param>
public sealed class TestModelListItem(TestModelInfo info, int stationCount, ModelCopyModule available, bool isCurrent, ModelCopyModule templateDependencies = ModelCopyModule.None, IReadOnlyList<string>? stationNames = null)
    : BarChip.Share.Localization.LocalizedBindableBase
{
    /// <summary>只读工位摘要，不在型号管理中编辑实际测试参数。</summary>
    public IReadOnlyList<string> StationNames { get; } = stationNames ?? Array.Empty<string>();
    public int ModuleCount => Enum.GetValues<ModelCopyModule>().Count(value => value != ModelCopyModule.None && available.HasFlag(value));
    public bool HasNoStations => StationCount == 0;
    [BarChip.Language.LocalizedProperty] public string ConfigurationSummary => BarChip.Language.LangService.Instance.Format("Ui01Settings", (HasNoStations ? BarChip.Language.LangService.Instance.GetValue("UiNoStationsConfigured") : BarChip.Language.LangService.Instance.Format("Ui0Stations", StationCount)), ModuleCount);
    /// <summary>
    /// 复制模板所需的配置模块。
    /// </summary>
    public ModelCopyModule TemplateDependencies { get; } = templateDependencies;
    /// <summary>
    /// 描述信息。
    /// </summary>
    public TestModelInfo Info { get; } = info;
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public Guid Id => Info.Id;
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name => Info.Name;
    /// <summary>
    /// 测试型号编码。
    /// </summary>
    public string Code => Info.Code;
    /// <summary>
    /// 工位数量。
    /// </summary>
    public int StationCount => stationCount;
    /// <summary>
    /// 来源型号已保存且可以复制的配置模块。
    /// </summary>
    public ModelCopyModule Available => available;
    /// <summary>
    /// 是否当前实例。
    /// </summary>
    public bool IsCurrent => isCurrent;
    /// <summary>
    /// 副标题。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string Subtitle => BarChip.Language.LangService.Instance.Format("Ui01Stations", Code, StationCount);
    /// <summary>
    /// 当前显示标签。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string CurrentLabel => IsCurrent ? BarChip.Language.LangService.Instance.GetValue("UiInUse") : "";
}

/// <summary>详情使用独立的只读项，避免浏览型号时改变新建表单的复制选择。</summary>
public sealed record SavedModelModule(string Title, string Description, bool IsSaved)
{
    [BarChip.Language.LocalizedProperty] public string Status => IsSaved ? BarChip.Language.LangService.Instance.GetValue("CalSavedSeries") : BarChip.Language.LangService.Instance.GetValue("DbModifiedShort");
}

public sealed record ModelDetailGroup(string Key, string Title, IReadOnlyList<SavedModelModule> Items)
{
    [BarChip.Language.LocalizedProperty] public string Summary => Items.Any(item => item.IsSaved)
        ? BarChip.Language.LangService.Instance.Format("Ui01Saved", Items.Count(item => item.IsSaved), Items.Count) : BarChip.Language.LangService.Instance.GetValue("UiNotSavedYet");
    public bool IsInitiallyExpanded => Key == "operation";
}

/// <summary>
/// 初始化 ModelModuleItem 实例。
/// </summary>
/// <param name="module">参与型号复制的配置模块。</param>
/// <param name="title">标题。</param>
/// <param name="description">描述信息。</param>
/// <param name="changed">状态变化后的回调。</param>
public sealed class ModelModuleItem(ModelCopyModule module, string title, string description, Action<ModelModuleItem> changed) : BarChip.Share.Localization.LocalizedBindableBase
{
    /// <summary>
    /// 参与型号复制的配置模块。
    /// </summary>
    public ModelCopyModule Module { get; } = module;
    /// <summary>
    /// 标题。
    /// </summary>
    public string Title { get; } = title;
    /// <summary>
    /// 描述信息。
    /// </summary>
    public string Description { get; } = description;
    /// <summary>
    /// 是否可用。
    /// </summary>
    public bool IsAvailable { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(CanSelect)); } }
    /// <summary>
    /// 是否为必填项。
    /// </summary>
    public bool IsRequired { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(CanSelect)); } }
    /// <summary>
    /// 是否允许选择。
    /// </summary>
    public bool CanSelect => IsAvailable && !IsRequired;
    /// <summary>
    /// 是否选中。
    /// </summary>
    public bool IsSelected { get; set { if (SetProperty(ref field, value)) changed(this); } }
}

public partial class TestModelDialogViewModel : BarChip.Share.Localization.LocalizedObservableValidator, IDialogResultable<bool?>
{
    private readonly AppContext _context;
    private Func<Guid, bool, Task<bool>> _switch = (_, _) => Task.FromResult(false);
    private Guid? _pendingModelId;
    private bool _updatingModules;
    private readonly HashSet<ModelCopyModule> _requestedModules = new();
    private bool _closeAfterDiscard;
    private void RaisePropertyChanged(string name) => OnPropertyChanged(name);

    [BarChip.Language.LocalizedProperty] public string ActiveModelName => Models.FirstOrDefault(item => item.IsCurrent)?.Name ?? BarChip.Language.LangService.Instance.GetValue("UiNotSelected");
    public bool HasSelectedModel => SelectedModel is not null;
    public bool HasNoSelection => !HasSelectedModel;
    public bool HasNoModels => ModelView.IsEmpty;
    public bool HasSearch => !string.IsNullOrEmpty(Search);
    public bool IsSelectedCurrent => SelectedModel?.IsCurrent == true;
    public bool HasNoStations => SelectedModel is { StationCount: 0 };
    public IReadOnlyList<string> DetailStationNames => SelectedModel?.StationNames ?? Array.Empty<string>();
    public IReadOnlyList<ModelDetailGroup> DetailGroups { get; private set; } = Array.Empty<ModelDetailGroup>();
    [BarChip.Language.LocalizedProperty] public string UseLabel => IsSelectedCurrent ? BarChip.Language.LangService.Instance.GetValue("UiInUse2") : BarChip.Language.LangService.Instance.GetValue("UiUseThisModel");
    [BarChip.Language.LocalizedProperty] public string FooterHint => IsSelectedCurrent ? BarChip.Language.LangService.Instance.GetValue("UiThisModelIsActiveInTheCurrentWorkspace") : BarChip.Language.LangService.Instance.GetValue("UiLoadThisModelSSavedSettingsAfterSwitching");
    public bool IsCopying => SelectedSource is not null;
    public bool IsBlankCreation => !IsCopying;
    public bool IsInteractive => !IsBusy && !IsConfirmationOpen;
    public bool CanRespond => !IsBusy;
    public bool CanBrowse => IsInteractive && !IsCreating;
    public bool CanCreate => IsInteractive && IsCreating && string.IsNullOrEmpty(CopyDependencyError);
    public bool IsConfirmationOpen => IsDeleteConfirmOpen || IsUnsavedOpen || IsDiscardConfirmOpen;
    public bool IsDiscardConfirmOpen { get; private set { if (SetProperty(ref field, value)) NotifyInteraction(); } }
    public string CopyDependencyError { get; private set => SetProperty(ref field, value); } = "";
    public bool IncludesDevices => AllModules.Any(item => item.Module == ModelCopyModule.Devices && item.IsSelected);
    [BarChip.Language.LocalizedProperty] public string CreateSummary => IsCopying ? BarChip.Language.LangService.Instance.Format("Ui0ConfigurationSwitchToItAfterCreation", SelectedCount) : BarChip.Language.LangService.Instance.GetValue("UiKeepTheCurrentModelActiveAfterCreation");
    [BarChip.Language.LocalizedProperty] public string ConfirmationTitle => IsDeleteConfirmOpen ? BarChip.Language.LangService.Instance.Format("UiDelete0", DetailTitle) : IsUnsavedOpen ? BarChip.Language.LangService.Instance.GetValue("UiCurrentModelHasUnsavedChanges") : BarChip.Language.LangService.Instance.GetValue("UiDiscardNewModel");
    [BarChip.Language.LocalizedProperty] public string ConfirmationMessage => IsDeleteConfirmOpen ? BarChip.Language.LangService.Instance.Format("UiModel0AndItsSavedParametersWillBeDeleted", DetailCode)
        : IsUnsavedOpen ? BarChip.Language.LangService.Instance.Format("UiChangesTo0AreUnsavedChooseHowToHandle", ActiveModelName, DetailTitle)
        : BarChip.Language.LangService.Instance.GetValue("UiTheNameCodeAndCopySelectionsWillBeDiscarded");

    /// <summary>忙碌和确认状态同时约束鼠标、键盘及命令入口，防止异步操作中途切换目标。</summary>
    private void NotifyInteraction()
    {
        foreach (var name in new[] { nameof(IsInteractive), nameof(CanRespond), nameof(CanBrowse), nameof(CanCreate), nameof(CanDelete), nameof(CanUse), nameof(IsConfirmationOpen), nameof(ConfirmationTitle), nameof(ConfirmationMessage) })
            RaisePropertyChanged(name);
    }
    /// <summary>
    /// 操作结果。
    /// </summary>
    public bool? Result { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 关闭窗口的回调。
    /// </summary>
    public Action? CloseAction { get; set; }
    /// <summary>
    /// 可选测试型号。
    /// </summary>
    public ObservableCollection<TestModelListItem> Models { get; } = new();
    /// <summary>
    /// 型号列表视图。
    /// </summary>
    public ICollectionView ModelView { get; } = CollectionViewSource.GetDefaultView(new ObservableCollection<TestModelListItem>());
    /// <summary>
    /// 可复制的运行配置模块。
    /// </summary>
    public IReadOnlyList<ModelModuleItem> OperationModules { get; }
    /// <summary>
    /// 可复制的测试配置模块。
    /// </summary>
    public IReadOnlyList<ModelModuleItem> TestModules { get; }
    /// <summary>
    /// 公共参数复制模块。
    /// </summary>
    public IReadOnlyList<ModelModuleItem> CommonModules { get; }
    /// <summary>
    /// 搜索文本。
    /// </summary>
    public string Search { get; set { if (SetProperty(ref field, value)) { ModelView.Refresh(); RaisePropertyChanged(nameof(HasNoModels)); RaisePropertyChanged(nameof(HasSearch)); } } } = "";
    /// <summary>
    /// 是否正在创建配置。
    /// </summary>
    public bool IsCreating { get; private set { if (SetProperty(ref field, value)) { RaisePropertyChanged(nameof(IsDetail)); NotifyInteraction(); } } }
    /// <summary>
    /// 是否显示详情。
    /// </summary>
    public bool IsDetail => !IsCreating;
    /// <summary>
    /// 运行参数分组是否展开。
    /// </summary>
    public bool IsOperationExpanded { get; set => SetProperty(ref field, value); } = true;
    /// <summary>
    /// 测试参数分组是否展开。
    /// </summary>
    public bool IsTestExpanded { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 公共参数分组是否展开。
    /// </summary>
    public bool IsCommonExpanded { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否显示删除确认。
    /// </summary>
    public bool IsDeleteConfirmOpen { get; private set { if (SetProperty(ref field, value)) NotifyInteraction(); } }
    /// <summary>
    /// 是否显示未保存修改提示。
    /// </summary>
    public bool IsUnsavedOpen { get; private set { if (SetProperty(ref field, value)) NotifyInteraction(); } }
    /// <summary>
    /// 是否正在执行操作。
    /// </summary>
    public bool IsBusy { get; private set { if (SetProperty(ref field, value)) NotifyInteraction(); } }
    /// <summary>
    /// 错误信息。
    /// </summary>
    public string Error { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 新名称输入。
    /// </summary>
    [Required(ErrorMessageResourceType = typeof(TestModelValidationMessages), ErrorMessageResourceName = nameof(TestModelValidationMessages.ModelNameRequired))]
    [StringLength(48, ErrorMessageResourceType = typeof(TestModelValidationMessages), ErrorMessageResourceName = nameof(TestModelValidationMessages.ModelNameLength))]
    [CustomValidation(typeof(TestModelDialogViewModel), nameof(ValidateName))]
    public string NewName { get; set => SetProperty(ref field, value ?? "", true); } = "";
    /// <summary>
    /// 新型号编码输入。
    /// </summary>
    [Required(ErrorMessageResourceType = typeof(TestModelValidationMessages), ErrorMessageResourceName = nameof(TestModelValidationMessages.ModelCodeRequired))]
    [StringLength(32, ErrorMessageResourceType = typeof(TestModelValidationMessages), ErrorMessageResourceName = nameof(TestModelValidationMessages.ModelCodeLength))]
    [CustomValidation(typeof(TestModelDialogViewModel), nameof(ValidateCode))]
    public string NewCode { get; set => SetProperty(ref field, value ?? "", true); } = "";

    public static ValidationResult? ValidateName(string value, ValidationContext context) =>
        ((TestModelDialogViewModel)context.ObjectInstance).Models.Any(item => item.Name.Equals(value?.Trim(), StringComparison.OrdinalIgnoreCase))
            ? new ValidationResult(BarChip.Language.LangService.Instance.GetValue("UiThisModelNameAlreadyExists")) : ValidationResult.Success;

    public static ValidationResult? ValidateCode(string value, ValidationContext context)
    {
        if (string.IsNullOrWhiteSpace(value)) return ValidationResult.Success;
        if (!System.Text.RegularExpressions.Regex.IsMatch(value.Trim(), "^[A-Za-z0-9][A-Za-z0-9_-]*$"))
            return new ValidationResult(BarChip.Language.LangService.Instance.GetValue("UiStartWithALetterOrNumberOnlyLettersNumbers"));
        return ((TestModelDialogViewModel)context.ObjectInstance).Models.Any(item => item.Code.Equals(value.Trim(), StringComparison.OrdinalIgnoreCase))
            ? new ValidationResult(BarChip.Language.LangService.Instance.GetValue("UiThisModelCodeAlreadyExists")) : ValidationResult.Success;
    }
    /// <summary>
    /// 当前选中的数量。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string SelectedCount => BarChip.Language.LangService.Instance.Format("Ui0SelectedItems", AllModules.Count(item => item.IsSelected));
    /// <summary>
    /// 运行配置分组标题。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string OperationGroupTitle => BarChip.Language.LangService.Instance.Format("UiRunAndStations01CanBeCopied", OperationModules.Count(item => item.IsSelected), OperationModules.Count(item => item.IsAvailable));
    /// <summary>
    /// 测试参数分组标题。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string TestGroupTitle => BarChip.Language.LangService.Instance.Format("UiStationParameters01CanBeCopied", TestModules.Count(item => item.IsSelected), TestModules.Count(item => item.IsAvailable));
    /// <summary>
    /// 公共参数分组标题。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string CommonGroupTitle => BarChip.Language.LangService.Instance.Format("UiCommonParameters01CanBeCopied", CommonModules.Count(item => item.IsSelected), CommonModules.Count(item => item.IsAvailable));
    /// <summary>
    /// 详情标题。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string DetailTitle => SelectedModel?.Name ?? BarChip.Language.LangService.Instance.GetValue("UiSelectAModel");
    /// <summary>
    /// 详情中的型号编码。
    /// </summary>
    public string DetailCode => SelectedModel?.Code ?? "";
    /// <summary>
    /// 详情中的工位信息。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string DetailStations => BarChip.Language.LangService.Instance.Format("Ui0Stations", SelectedModel?.StationCount ?? 0);
    /// <summary>
    /// 详情中的配置模块。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string DetailModules => BarChip.Language.LangService.Instance.Format("Ui0SavedModules", CountFlags(SelectedModel?.Available ?? ModelCopyModule.None));
    /// <summary>
    /// 详情摘要。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string DetailSummary => SelectedModel is null ? ""
        : BarChip.Language.LangService.Instance.Format("Ui0RunAndStationItems", CountGroup(SelectedModel.Available, OperationModules)) +
          BarChip.Language.LangService.Instance.Format("Ui0StationTestItems", CountGroup(SelectedModel.Available, TestModules)) +
          BarChip.Language.LangService.Instance.Format("Ui0CommonParameters", CountGroup(SelectedModel.Available, CommonModules));
    /// <summary>
    /// 详情中的更新时间。
    /// </summary>
    public string DetailUpdated => SelectedModel?.Info.UpdatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "";
    /// <summary>
    /// 是否允许删除。
    /// </summary>
    public bool CanDelete => SelectedModel is { IsCurrent: false } && Models.Count > 1 && CanBrowse;
    /// <summary>
    /// 是否允许使用当前配置。
    /// </summary>
    public bool CanUse => SelectedModel is { IsCurrent: false } && CanBrowse;

    /// <summary>
    /// 当前选中的型号或编辑模型。
    /// </summary>
    public TestModelListItem? SelectedModel
    {
        get;
        set
        {
            if (!SetProperty(ref field, value)) return;
            IsCreating = false;
            IsDeleteConfirmOpen = false;
            DetailGroups = new[]
            {
                DetailGroup("operation", BarChip.Language.LangService.Instance.GetValue("UiRunAndStations"), OperationModules),
                DetailGroup("test", BarChip.Language.LangService.Instance.GetValue("UiStationTestParameters"), TestModules),
                DetailGroup("common", BarChip.Language.LangService.Instance.GetValue("TsvMenuOther"), CommonModules)
            };
            foreach (var name in new[] { nameof(DetailTitle), nameof(DetailCode), nameof(DetailStations),
                nameof(DetailModules), nameof(DetailSummary), nameof(DetailUpdated), nameof(CanDelete), nameof(CanUse),
                nameof(DetailGroups), nameof(DetailStationNames), nameof(HasSelectedModel), nameof(HasNoSelection), nameof(HasNoStations),
                nameof(IsSelectedCurrent), nameof(UseLabel), nameof(FooterHint) }) RaisePropertyChanged(name);
        }
    }

    /// <summary>
    /// 当前选中的数据来源。
    /// </summary>
    public TestModelListItem? SelectedSource
    {
        get;
        set
        {
            if (!SetProperty(ref field, value)) return;
            UpdateSource();
            RaisePropertyChanged(nameof(IsCopying));
            RaisePropertyChanged(nameof(IsBlankCreation));
            RaisePropertyChanged(nameof(CreateSummary));
        }
    }

    /// <summary>
    /// 全部可复制配置模块。
    /// </summary>
    private IReadOnlyList<ModelModuleItem> AllModules => OperationModules.Concat(TestModules).Concat(CommonModules).ToArray();

    private ModelDetailGroup DetailGroup(string key, string title, IEnumerable<ModelModuleItem> items) => new(key, title,
        items.Select(item => new SavedModelModule(item.Title, item.Description, SelectedModel?.Available.HasFlag(item.Module) == true)).ToArray());

    /// <summary>
    /// 初始化 TestModelDialogViewModel 实例。
    /// </summary>
    /// <param name="context">应用型号与测试参数上下文。</param>
    public TestModelDialogViewModel(AppContext context)
    {
        _context = context;
        OperationModules = new[]
        {
            new ModelModuleItem(ModelCopyModule.Run, BarChip.Language.LangService.Instance.GetValue("UiRunDefaults"), BarChip.Language.LangService.Instance.GetValue("UiTestModeMagazineAndBarChipLayout"), OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Stations, BarChip.Language.LangService.Instance.GetValue("UiStationStructure"), BarChip.Language.LangService.Instance.GetValue("UiStationNamesOrderAndPrefixes"), OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Devices, BarChip.Language.LangService.Instance.GetValue("UiDeviceBindings"), BarChip.Language.LangService.Instance.GetValue("UiHardwareBindingsVerifyAfterCopying"), OnModuleChanged)
        };
        TestModules = new[]
        {
            new ModelModuleItem(ModelCopyModule.Liv, BarChip.Language.LangService.Instance.GetValue("UiPowerLIV"), BarChip.Language.LangService.Instance.GetValue("UiCurrentPulseAndScanSettings"), OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Metering, BarChip.Language.LangService.Instance.GetValue("UiMeteringPoints"), BarChip.Language.LangService.Instance.GetValue("UiTestPointsAndMeteringSettings"), OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Measurements, BarChip.Language.LangService.Instance.GetValue("UiMeasurementPointSettings"), BarChip.Language.LangService.Instance.GetValue("UiAllDeclaredMeasurementCollectionSourcesAndSettings"), OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Ea, BarChip.Language.LangService.Instance.GetValue("UiEATest"), BarChip.Language.LangService.Instance.GetValue("UiEAScanSettings"), OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Temperature, BarChip.Language.LangService.Instance.GetValue("TsvMenuTemperature"), BarChip.Language.LangService.Instance.GetValue("UiTemperatureModeTargetToleranceAndColor"), OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Grade, BarChip.Language.LangService.Instance.GetValue("UiPropertyBinning"), BarChip.Language.LangService.Instance.GetValue("UiEnabledPropertiesAndBinRanges"), OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Qualification, BarChip.Language.LangService.Instance.GetValue("TsvMenuQualification"), BarChip.Language.LangService.Instance.GetValue("UiAvailablePropertiesCriteriaAndPassRanges"), OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Plots, BarChip.Language.LangService.Instance.GetValue("TsvMenuCurvilinear"), BarChip.Language.LangService.Instance.GetValue("UiChartTypesAxesAndLinksForEachStation"), OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Flow, BarChip.Language.LangService.Instance.GetValue("TsvMenuFlow"), BarChip.Language.LangService.Instance.GetValue("UiNodesConnectionsAndScriptParameters"), OnModuleChanged)
        };
        CommonModules = new[]
        {
            new ModelModuleItem(ModelCopyModule.TemplateCsv, BarChip.Language.LangService.Instance.GetValue("CsvTemplateTitle"), BarChip.Language.LangService.Instance.GetValue("UiFileNotesDataColumnsAndValueBindings"), OnModuleChanged)
        };
        ModelView = CollectionViewSource.GetDefaultView(Models);
        ModelView.Filter = item => item is TestModelListItem model &&
            (string.IsNullOrWhiteSpace(Search) || $"{model.Name} {model.Code}".Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 初始化 TestModelDialogViewModel 实例。
    /// </summary>
    public TestModelDialogViewModel() : this(AppContext.Instance) { }

    /// <summary>
    /// 初始化当前对象的编辑或运行状态。
    /// </summary>
    /// <param name="switchModel">切换型号的异步回调。</param>
    public void Initialize(Func<Guid, bool, Task<bool>> switchModel) => _switch = switchModel;

    /// <summary>
    /// 在页面加载后异步初始化内容。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand]
    private async Task LoadedAsync()
    {
        if (Models.Count > 0 || IsBusy) return;
        await RefreshAsync(_context.ActiveModel?.Id);
    }

    /// <summary>
    /// 刷新界面或缓存中的当前状态。
    /// </summary>
    /// <param name="selectId">加载后需要选中的标识。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    private async Task RefreshAsync(Guid? selectId)
    {
        if (_context.Models is null) return;
        IsBusy = true; Error = "";
        try
        {
            await _context.InitParam;
            var infos = await _context.Models.ListAsync();
            var items = new List<TestModelListItem>();
            foreach (var info in infos)
            {
                var package = await _context.Models.LoadAsync(info.Id);
                items.Add(new(info, package.Condition.StationConditions.Count,
                    _context.Models.AvailableModules(package), info.Id == _context.ActiveModel?.Id, package.TemplateDependencies,
                    package.Condition.StationConditions.Select((station, index) => station.Info?.Description ?? BarChip.Language.LangService.Instance.Format("UiStation0", index + 1)).ToArray()));
            }
            Models.Clear();
            foreach (var item in items) Models.Add(item);
            SelectedModel = Models.FirstOrDefault(item => item.Id == (selectId ?? _context.ActiveModel?.Id)) ?? Models.FirstOrDefault();
            ModelView.Refresh();
            RaisePropertyChanged(nameof(CanDelete));
            RaisePropertyChanged(nameof(ActiveModelName));
            RaisePropertyChanged(nameof(HasNoModels));
        }
        catch (Exception ex) { Error = ex.GetBaseException().Message; }
        finally { IsBusy = false; RaisePropertyChanged(nameof(CanDelete)); RaisePropertyChanged(nameof(CanUse)); }
    }

    /// <summary>
    /// 进入测试型号创建模式。
    /// </summary>
    [RelayCommand]
    private void StartCreate()
    {
        if (!CanBrowse) return;
        NewName = NewCode = "";
        ClearErrors();
        SelectedSource = null;
        UpdateSource();
        IsOperationExpanded = true;
        IsTestExpanded = true;
        IsCommonExpanded = true;
        IsCreating = true;
        Error = "";
    }

    /// <summary>
    /// 复制当前选中项。
    /// </summary>
    [RelayCommand]
    private void CopySelected()
    {
        if (SelectedModel is null || !CanBrowse) return;
        StartCreate();
        SelectedSource = SelectedModel;
    }

    /// <summary>
    /// 取消新型号创建并清理输入。
    /// </summary>
    [RelayCommand] private void CancelCreate() => RequestLeaveCreate(false);

    private void RequestLeaveCreate(bool close)
    {
        if (!IsInteractive) return;
        _closeAfterDiscard = close;
        if (!string.IsNullOrWhiteSpace(NewName) || !string.IsNullOrWhiteSpace(NewCode)) { IsDiscardConfirmOpen = true; return; }
        LeaveCreate();
    }

    private void LeaveCreate()
    {
        IsDiscardConfirmOpen = false;
        IsCreating = false;
        Error = "";
        ClearErrors();
        if (_closeAfterDiscard) { Result = false; CloseAction?.Invoke(); }
        _closeAfterDiscard = false;
    }

    [RelayCommand] private void ConfirmDiscard() { if (!IsBusy && IsDiscardConfirmOpen) LeaveCreate(); }
    [RelayCommand] private void CancelDiscard() { if (!IsBusy) { IsDiscardConfirmOpen = false; _closeAfterDiscard = false; } }
    [RelayCommand] private void ClearSearch() { if (CanBrowse) Search = ""; }
    [RelayCommand] private void CopyFromExisting() { if (IsInteractive) SelectedSource = Models.FirstOrDefault(item => item.IsCurrent) ?? Models.FirstOrDefault(); }
    /// <summary>
    /// 创建说明区与数据表之间是否保留空行。
    /// </summary>
    [RelayCommand] private void CreateBlank() { if (IsInteractive) SelectedSource = null; }
    /// <summary>
    /// 选择复制型号所建议的配置模块。
    /// </summary>
    [RelayCommand] private void SelectRecommended() => SelectModules(AllModules.Where(item => item.Module != ModelCopyModule.Devices && item.IsAvailable).Select(item => item.Module));
    /// <summary>
    /// 选择全部条目。
    /// </summary>
    [RelayCommand] private void SelectAll() => SelectModules(AllModules.Where(item => item.IsAvailable).Select(item => item.Module));
    /// <summary>
    /// 清除模块集合。
    /// </summary>
    [RelayCommand] private void ClearModules() => SelectModules(Array.Empty<ModelCopyModule>());

    /// <summary>
    /// 更新数据来源。
    /// </summary>
    private void UpdateSource() => SelectModules(SelectedSource is null ? Array.Empty<ModelCopyModule>() :
        AllModules.Where(item => item.Module != ModelCopyModule.Devices && SelectedSource.Available.HasFlag(item.Module)).Select(item => item.Module));

    /// <summary>
    /// 选择模块集合。
    /// </summary>
    /// <param name="modules">模块集合。</param>
    private void SelectModules(IEnumerable<ModelCopyModule> modules)
    {
        var selected = modules.ToHashSet();
        _requestedModules.Clear();
        _updatingModules = true;
        try
        {
            foreach (var item in AllModules)
            {
                item.IsAvailable = SelectedSource?.Available.HasFlag(item.Module) == true;
                item.IsRequired = false;
                item.IsSelected = item.IsAvailable && selected.Contains(item.Module);
                if (item.IsSelected) _requestedModules.Add(item.Module);
            }
        }
        finally { _updatingModules = false; }
        OnModuleChanged();
    }

    /// <summary>
    /// 在权限模块变化后更新关联状态。
    /// </summary>
    private void OnModuleChanged(ModelModuleItem? changed = null)
    {
        if (_updatingModules) return;
        // 主动选择与依赖选择分开保存；取消上游模块时不会留下误选的工位或测量点。
        if (changed is not null)
        {
            if (changed.IsSelected) _requestedModules.Add(changed.Module);
            else _requestedModules.Remove(changed.Module);
        }
        var requested = _requestedModules.Aggregate(ModelCopyModule.None, (flags, module) => flags | module);
        var dependencies = requested.HasFlag(ModelCopyModule.TemplateCsv)
            ? SelectedSource?.TemplateDependencies ?? ModelCopyModule.None : ModelCopyModule.None;
        if (((requested | dependencies) & (ModelCopyModule.Grade | ModelCopyModule.Qualification)) != 0)
            dependencies |= ModelCopyModule.Measurements;
        if ((requested | dependencies).HasFlag(ModelCopyModule.Devices) || TestModules.Any(item => (requested | dependencies).HasFlag(item.Module)))
            dependencies |= ModelCopyModule.Stations;
        _updatingModules = true;
        try
        {
            foreach (var item in AllModules)
            {
                item.IsRequired = dependencies.HasFlag(item.Module);
                item.IsSelected = (requested | dependencies).HasFlag(item.Module);
            }
        }
        finally { _updatingModules = false; }
        CopyDependencyError = AllModules.Any(item => item.IsSelected && !item.IsAvailable) ? BarChip.Language.LangService.Instance.GetValue("UiTheSourceLacksRequiredSettingsAdjustTheCopyScope") : "";
        RaisePropertyChanged(nameof(SelectedCount));
        RaisePropertyChanged(nameof(OperationGroupTitle));
        RaisePropertyChanged(nameof(TestGroupTitle));
        RaisePropertyChanged(nameof(CommonGroupTitle));
        RaisePropertyChanged(nameof(IncludesDevices));
        RaisePropertyChanged(nameof(CreateSummary));
        RaisePropertyChanged(nameof(CanCreate));
    }

    /// <summary>
    /// 根据输入配置创建实例。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand]
    private async Task CreateAsync()
    {
        if (!CanCreate || _context.Models is null) return;
        ValidateAllProperties();
        if (HasErrors) return;
        IsBusy = true; Error = "";
        try
        {
            var modules = AllModules.Where(item => item.IsSelected).Aggregate(ModelCopyModule.None, (value, item) => value | item.Module);
            var created = await _context.Models.CreateAsync(NewName, NewCode, SelectedSource?.Id, modules);
            Search = "";
            await RefreshAsync(created.Info.Id);
            IsCreating = false;
        }
        catch (Exception ex) { Error = ex.GetBaseException().Message; }
        finally { IsBusy = false; }
    }

    /// <summary>
    /// 应用选中的测试型号。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand]
    private async Task UseAsync()
    {
        if (!CanUse || SelectedModel is null) return;
        _pendingModelId = SelectedModel.Id;
        if (_context.HasUnsavedModelChanges) { IsUnsavedOpen = true; return; }
        await PerformSwitchAsync(false);
    }

    /// <summary>
    /// 保存当前型号的未提交修改并切换型号。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand] private Task SaveAndSwitchAsync() => PerformSwitchAsync(true);
    /// <summary>
    /// 放弃当前型号的未保存修改并切换型号。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand] private Task DiscardAndSwitchAsync() => PerformSwitchAsync(false);
    /// <summary>
    /// 取消当前型号切换。
    /// </summary>
    [RelayCommand] private void CancelSwitch() { if (!IsBusy) { IsUnsavedOpen = false; _pendingModelId = null; } }

    /// <summary>
    /// 执行已确认的型号切换。
    /// </summary>
    /// <param name="saveChanges">是否先保存当前修改。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    private async Task PerformSwitchAsync(bool saveChanges)
    {
        if (IsBusy || _pendingModelId is not { } id) return;
        IsBusy = true; Error = "";
        try
        {
            if (await _switch(id, saveChanges)) { IsUnsavedOpen = false; Result = true; CloseAction?.Invoke(); }
            else { IsUnsavedOpen = false; await RefreshAsync(_context.ActiveModel?.Id); }
        }
        catch (Exception ex) { IsUnsavedOpen = false; Error = ex.GetBaseException().Message; }
        finally { IsBusy = false; _pendingModelId = null; }
    }

    /// <summary>
    /// 打开删除型号的确认提示。
    /// </summary>
    [RelayCommand] private void AskDelete() { if (CanDelete) IsDeleteConfirmOpen = true; }
    /// <summary>
    /// 取消待执行的型号删除。
    /// </summary>
    [RelayCommand] private void CancelDelete() { if (!IsBusy) IsDeleteConfirmOpen = false; }
    /// <summary>
    /// 确认并删除选中的测试型号。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand]
    private async Task ConfirmDeleteAsync()
    {
        if (IsBusy || !IsDeleteConfirmOpen || SelectedModel is not { IsCurrent: false } || Models.Count <= 1 || _context.Models is null) return;
        var id = SelectedModel.Id;
        IsBusy = true; Error = "";
        try { await _context.Models.DeleteAsync(id); IsDeleteConfirmOpen = false; await RefreshAsync(_context.ActiveModel?.Id); }
        catch (Exception ex) { IsDeleteConfirmOpen = false; Error = ex.GetBaseException().Message; }
        finally { IsBusy = false; }
    }

    /// <summary>
    /// 取消型号选择并关闭对话框。
    /// </summary>
    [RelayCommand] private void Close()
    {
        if (IsBusy) return;
        if (IsConfirmationOpen) { CancelConfirmation(); return; }
        if (IsCreating) { RequestLeaveCreate(true); return; }
        Result = false;
        CloseAction?.Invoke();
    }

    [RelayCommand] private void CancelConfirmation()
    {
        if (IsBusy) return;
        CancelDelete();
        CancelSwitch();
        CancelDiscard();
    }
    /// <summary>
    /// 统计已选择的配置模块标志数量。
    /// </summary>
    /// <param name="modules">参与型号复制的配置模块。</param>
    /// <returns>已设置的配置模块标志数量。</returns>
    private static int CountFlags(ModelCopyModule modules) => Enum.GetValues<ModelCopyModule>().Count(value => value != ModelCopyModule.None && modules.HasFlag(value));
    /// <summary>
    /// 统计指定分组中已选择的配置模块数量。
    /// </summary>
    /// <param name="available">参与型号复制的配置模块。</param>
    /// <param name="group">分组。</param>
    /// <returns>指定分组中已选择的模块数量。</returns>
    private static int CountGroup(ModelCopyModule available, IEnumerable<ModelModuleItem> group) =>
        group.Count(item => available.HasFlag(item.Module));
}
