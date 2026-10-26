using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using BarChip.View.Store;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public sealed class TestModelListItem(TestModelInfo info, int stationCount, ModelCopyModule available, bool isCurrent)
{
    public TestModelInfo Info { get; } = info;
    public Guid Id => Info.Id;
    public string Name => Info.Name;
    public string Code => Info.Code;
    public int StationCount => stationCount;
    public ModelCopyModule Available => available;
    public bool IsCurrent => isCurrent;
    public string Subtitle => $"{Code} · {StationCount} 个工位";
    public string CurrentLabel => IsCurrent ? "当前" : "";
}

public sealed class ModelModuleItem(ModelCopyModule module, string title, string description, Action changed) : BindableBase
{
    public ModelCopyModule Module { get; } = module;
    public string Title { get; } = title;
    public string Description { get; } = description;
    public bool IsAvailable { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(CanSelect)); } }
    public bool IsRequired { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(CanSelect)); } }
    public bool CanSelect => IsAvailable && !IsRequired;
    public bool IsSelected { get; set { if (SetProperty(ref field, value)) changed(); } }
}

public partial class TestModelDialogViewModel : BindableBase, IDialogResultable<bool?>
{
    private readonly AppContext _context;
    private Func<Guid, bool, Task<bool>> _switch = (_, _) => Task.FromResult(false);
    private Guid? _pendingModelId;
    private bool _updatingModules;
    public bool? Result { get; set => SetProperty(ref field, value); }
    public Action? CloseAction { get; set; }
    public ObservableCollection<TestModelListItem> Models { get; } = new();
    public ICollectionView ModelView { get; } = CollectionViewSource.GetDefaultView(new ObservableCollection<TestModelListItem>());
    public IReadOnlyList<ModelModuleItem> OperationModules { get; }
    public IReadOnlyList<ModelModuleItem> TestModules { get; }
    public IReadOnlyList<ModelModuleItem> CommonModules { get; }
    public string Search { get; set { if (SetProperty(ref field, value)) ModelView.Refresh(); } } = "";
    public bool IsCreating { get; private set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(IsDetail)); } }
    public bool IsDetail => !IsCreating;
    public bool IsOperationExpanded { get; set => SetProperty(ref field, value); } = true;
    public bool IsTestExpanded { get; set => SetProperty(ref field, value); }
    public bool IsCommonExpanded { get; set => SetProperty(ref field, value); }
    public bool IsDeleteConfirmOpen { get; private set => SetProperty(ref field, value); }
    public bool IsUnsavedOpen { get; private set => SetProperty(ref field, value); }
    public bool IsBusy { get; private set => SetProperty(ref field, value); }
    public string Error { get; private set => SetProperty(ref field, value); } = "";
    public string NewName { get; set => SetProperty(ref field, value); } = "";
    public string NewCode { get; set => SetProperty(ref field, value); } = "";
    public string SelectedCount => $"已选 {AllModules.Count(item => item.IsSelected)} 项";
    public string OperationGroupTitle => $"运行与工位  ·  {OperationModules.Count(item => item.IsSelected)} / {OperationModules.Count}";
    public string TestGroupTitle => $"工位测试参数  ·  {TestModules.Count(item => item.IsSelected)} / {TestModules.Count}";
    public string CommonGroupTitle => $"公共参数  ·  {CommonModules.Count(item => item.IsSelected)} / {CommonModules.Count}";
    public string DetailTitle => SelectedModel?.Name ?? "请选择型号";
    public string DetailCode => SelectedModel?.Code ?? "";
    public string DetailStations => $"{SelectedModel?.StationCount ?? 0} 个工位";
    public string DetailModules => $"{CountFlags(SelectedModel?.Available ?? ModelCopyModule.None)} 项已保存模块";
    public string DetailSummary => SelectedModel is null ? ""
        : $"运行与工位 {CountGroup(SelectedModel.Available, OperationModules)} 项 · " +
          $"工位测试 {CountGroup(SelectedModel.Available, TestModules)} 项 · " +
          $"公共参数 {CountGroup(SelectedModel.Available, CommonModules)} 项";
    public string DetailUpdated => SelectedModel?.Info.UpdatedAt.ToLocalTime().ToString("yyyy-MM-dd") ?? "";
    public bool CanDelete => SelectedModel is { IsCurrent: false } && Models.Count > 1 && !IsBusy;
    public bool CanUse => SelectedModel is { IsCurrent: false } && !IsBusy;

    public TestModelListItem? SelectedModel
    {
        get;
        set
        {
            if (!SetProperty(ref field, value)) return;
            IsCreating = false;
            IsDeleteConfirmOpen = false;
            foreach (var name in new[] { nameof(DetailTitle), nameof(DetailCode), nameof(DetailStations),
                nameof(DetailModules), nameof(DetailSummary), nameof(DetailUpdated), nameof(CanDelete), nameof(CanUse) }) RaisePropertyChanged(name);
        }
    }

    public TestModelListItem? SelectedSource
    {
        get;
        set { if (SetProperty(ref field, value)) UpdateSource(); }
    }

    private IReadOnlyList<ModelModuleItem> AllModules => OperationModules.Concat(TestModules).Concat(CommonModules).ToArray();

    public TestModelDialogViewModel(AppContext context)
    {
        _context = context;
        OperationModules = new[]
        {
            new ModelModuleItem(ModelCopyModule.Run, "运行默认值", "测试模式、料盒与 Bar / Chip 布局", OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Stations, "工位结构", "工位名称、顺序和前缀", OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Devices, "设备绑定", "硬件关联；复制后需核对", OnModuleChanged)
        };
        TestModules = new[]
        {
            new ModelModuleItem(ModelCopyModule.Liv, "加电 / LIV", "电流、脉冲及扫描条件", OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Metering, "计量点", "测试点与计量条件", OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Spectrum, "光谱测试", "光谱点和采集条件", OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Ea, "EA 测试", "EA 扫描条件", OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Temperature, "温度条件", "温控模式、目标、误差与显示颜色", OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Grade, "属性分档", "属性启用和档位范围", OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Qualification, "合格条件", "可选属性、判断行和合格范围", OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Flow, "流程配置", "节点、连线与脚本参数", OnModuleChanged)
        };
        CommonModules = new[]
        {
            new ModelModuleItem(ModelCopyModule.Plots, "曲线坐标", "曲线类型、坐标与关联", OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Csv, "CSV 导出", "字段、表头和导出规则", OnModuleChanged)
        };
        ModelView = CollectionViewSource.GetDefaultView(Models);
        ModelView.Filter = item => item is TestModelListItem model &&
            (string.IsNullOrWhiteSpace(Search) || $"{model.Name} {model.Code}".Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public TestModelDialogViewModel() : this(AppContext.Instance) { }

    public void Initialize(Func<Guid, bool, Task<bool>> switchModel) => _switch = switchModel;

    [RelayCommand]
    private async Task LoadedAsync()
    {
        if (Models.Count > 0 || IsBusy) return;
        await RefreshAsync(_context.ActiveModel?.Id);
    }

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
                    _context.Models.AvailableModules(package), info.Id == _context.ActiveModel?.Id));
            }
            Models.Clear();
            foreach (var item in items) Models.Add(item);
            SelectedModel = Models.FirstOrDefault(item => item.Id == selectId) ?? Models.FirstOrDefault();
            ModelView.Refresh();
            RaisePropertyChanged(nameof(CanDelete));
        }
        catch (Exception ex) { Error = ex.GetBaseException().Message; }
        finally { IsBusy = false; RaisePropertyChanged(nameof(CanDelete)); RaisePropertyChanged(nameof(CanUse)); }
    }

    [RelayCommand]
    private void StartCreate()
    {
        NewName = NewCode = "";
        SelectedSource = Models.FirstOrDefault(item => item.IsCurrent);
        UpdateSource();
        IsOperationExpanded = true;
        IsTestExpanded = false;
        IsCommonExpanded = false;
        IsCreating = true;
        Error = "";
    }

    [RelayCommand]
    private void CopySelected()
    {
        if (SelectedModel is null) return;
        StartCreate();
        SelectedSource = SelectedModel;
    }

    [RelayCommand] private void CancelCreate() { IsCreating = false; Error = ""; }
    [RelayCommand] private void CreateBlank() => SelectedSource = null;
    [RelayCommand] private void SelectRecommended() => SelectModules(AllModules.Where(item => item.Module != ModelCopyModule.Devices && item.IsAvailable).Select(item => item.Module));
    [RelayCommand] private void SelectAll() => SelectModules(AllModules.Where(item => item.IsAvailable).Select(item => item.Module));
    [RelayCommand] private void ClearModules() => SelectModules(Array.Empty<ModelCopyModule>());

    private void UpdateSource() => SelectModules(SelectedSource is null ? Array.Empty<ModelCopyModule>() :
        AllModules.Where(item => item.Module != ModelCopyModule.Devices && SelectedSource.Available.HasFlag(item.Module)).Select(item => item.Module));

    private void SelectModules(IEnumerable<ModelCopyModule> modules)
    {
        var selected = modules.ToHashSet();
        _updatingModules = true;
        try
        {
            foreach (var item in AllModules)
            {
                item.IsAvailable = SelectedSource?.Available.HasFlag(item.Module) == true;
                item.IsRequired = false;
                item.IsSelected = item.IsAvailable && selected.Contains(item.Module);
            }
        }
        finally { _updatingModules = false; }
        OnModuleChanged();
    }

    private void OnModuleChanged()
    {
        if (_updatingModules) return;
        var station = OperationModules.Single(item => item.Module == ModelCopyModule.Stations);
        var required = TestModules.Any(item => item.IsSelected) || OperationModules.Any(item => item.Module == ModelCopyModule.Devices && item.IsSelected);
        _updatingModules = true;
        try { station.IsRequired = required; if (required) station.IsSelected = true; }
        finally { _updatingModules = false; }
        RaisePropertyChanged(nameof(SelectedCount));
        RaisePropertyChanged(nameof(OperationGroupTitle));
        RaisePropertyChanged(nameof(TestGroupTitle));
        RaisePropertyChanged(nameof(CommonGroupTitle));
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        if (IsBusy || _context.Models is null) return;
        IsBusy = true; Error = "";
        try
        {
            var modules = AllModules.Where(item => item.IsSelected).Aggregate(ModelCopyModule.None, (value, item) => value | item.Module);
            var created = await _context.Models.CreateAsync(NewName, NewCode, SelectedSource?.Id, modules);
            await RefreshAsync(created.Info.Id);
            IsCreating = false;
        }
        catch (Exception ex) { Error = ex.GetBaseException().Message; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task UseAsync()
    {
        if (!CanUse || SelectedModel is null) return;
        _pendingModelId = SelectedModel.Id;
        if (_context.HasUnsavedModelChanges) { IsUnsavedOpen = true; return; }
        await PerformSwitchAsync(false);
    }

    [RelayCommand] private Task SaveAndSwitchAsync() => PerformSwitchAsync(true);
    [RelayCommand] private Task DiscardAndSwitchAsync() => PerformSwitchAsync(false);
    [RelayCommand] private void CancelSwitch() { IsUnsavedOpen = false; _pendingModelId = null; }

    private async Task PerformSwitchAsync(bool saveChanges)
    {
        if (_pendingModelId is not { } id) return;
        IsBusy = true; Error = "";
        try
        {
            if (await _switch(id, saveChanges)) { IsUnsavedOpen = false; Result = true; CloseAction?.Invoke(); }
            else { IsUnsavedOpen = false; await RefreshAsync(_context.ActiveModel?.Id); }
        }
        catch (Exception ex) { IsUnsavedOpen = false; Error = ex.GetBaseException().Message; }
        finally { IsBusy = false; _pendingModelId = null; }
    }

    [RelayCommand] private void AskDelete() { if (CanDelete) IsDeleteConfirmOpen = true; }
    [RelayCommand] private void CancelDelete() => IsDeleteConfirmOpen = false;
    [RelayCommand]
    private async Task ConfirmDeleteAsync()
    {
        if (!CanDelete || SelectedModel is null || _context.Models is null) return;
        var id = SelectedModel.Id;
        IsBusy = true; Error = "";
        try { await _context.Models.DeleteAsync(id); IsDeleteConfirmOpen = false; await RefreshAsync(_context.ActiveModel?.Id); }
        catch (Exception ex) { Error = ex.GetBaseException().Message; }
        finally { IsBusy = false; }
    }

    [RelayCommand] private void Close() { Result = false; CloseAction?.Invoke(); }
    private static int CountFlags(ModelCopyModule modules) => Enum.GetValues<ModelCopyModule>().Count(value => value != ModelCopyModule.None && modules.HasFlag(value));
    private static int CountGroup(ModelCopyModule available, IEnumerable<ModelModuleItem> group) =>
        group.Count(item => available.HasFlag(item.Module));
}
