using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using BarChip.View.Store;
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
public sealed class TestModelListItem(TestModelInfo info, int stationCount, ModelCopyModule available, bool isCurrent, ModelCopyModule templateDependencies = ModelCopyModule.None)
{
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
    public string Subtitle => $"{Code} · {StationCount} 个工位";
    /// <summary>
    /// 当前显示标签。
    /// </summary>
    public string CurrentLabel => IsCurrent ? "当前" : "";
}

/// <summary>
/// 初始化 ModelModuleItem 实例。
/// </summary>
/// <param name="module">参与型号复制的配置模块。</param>
/// <param name="title">标题。</param>
/// <param name="description">描述信息。</param>
/// <param name="changed">状态变化后的回调。</param>
public sealed class ModelModuleItem(ModelCopyModule module, string title, string description, Action changed) : BindableBase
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
    public bool IsSelected { get; set { if (SetProperty(ref field, value)) changed(); } }
}

public partial class TestModelDialogViewModel : BindableBase, IDialogResultable<bool?>
{
    private readonly AppContext _context;
    private Func<Guid, bool, Task<bool>> _switch = (_, _) => Task.FromResult(false);
    private Guid? _pendingModelId;
    private bool _updatingModules;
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
    public string Search { get; set { if (SetProperty(ref field, value)) ModelView.Refresh(); } } = "";
    /// <summary>
    /// 是否正在创建配置。
    /// </summary>
    public bool IsCreating { get; private set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(IsDetail)); } }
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
    public bool IsDeleteConfirmOpen { get; private set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否显示未保存修改提示。
    /// </summary>
    public bool IsUnsavedOpen { get; private set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否正在执行操作。
    /// </summary>
    public bool IsBusy { get; private set => SetProperty(ref field, value); }
    /// <summary>
    /// 错误信息。
    /// </summary>
    public string Error { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 新名称输入。
    /// </summary>
    public string NewName { get; set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 新型号编码输入。
    /// </summary>
    public string NewCode { get; set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 当前选中的数量。
    /// </summary>
    public string SelectedCount => $"已选 {AllModules.Count(item => item.IsSelected)} 项";
    /// <summary>
    /// 运行配置分组标题。
    /// </summary>
    public string OperationGroupTitle => $"运行与工位  ·  {OperationModules.Count(item => item.IsSelected)} / {OperationModules.Count}";
    /// <summary>
    /// 测试参数分组标题。
    /// </summary>
    public string TestGroupTitle => $"工位测试参数  ·  {TestModules.Count(item => item.IsSelected)} / {TestModules.Count}";
    /// <summary>
    /// 公共参数分组标题。
    /// </summary>
    public string CommonGroupTitle => $"公共参数  ·  {CommonModules.Count(item => item.IsSelected)} / {CommonModules.Count}";
    /// <summary>
    /// 详情标题。
    /// </summary>
    public string DetailTitle => SelectedModel?.Name ?? "请选择型号";
    /// <summary>
    /// 详情中的型号编码。
    /// </summary>
    public string DetailCode => SelectedModel?.Code ?? "";
    /// <summary>
    /// 详情中的工位信息。
    /// </summary>
    public string DetailStations => $"{SelectedModel?.StationCount ?? 0} 个工位";
    /// <summary>
    /// 详情中的配置模块。
    /// </summary>
    public string DetailModules => $"{CountFlags(SelectedModel?.Available ?? ModelCopyModule.None)} 项已保存模块";
    /// <summary>
    /// 详情摘要。
    /// </summary>
    public string DetailSummary => SelectedModel is null ? ""
        : $"运行与工位 {CountGroup(SelectedModel.Available, OperationModules)} 项 · " +
          $"工位测试 {CountGroup(SelectedModel.Available, TestModules)} 项 · " +
          $"公共参数 {CountGroup(SelectedModel.Available, CommonModules)} 项";
    /// <summary>
    /// 详情中的更新时间。
    /// </summary>
    public string DetailUpdated => SelectedModel?.Info.UpdatedAt.ToLocalTime().ToString("yyyy-MM-dd") ?? "";
    /// <summary>
    /// 是否允许删除。
    /// </summary>
    public bool CanDelete => SelectedModel is { IsCurrent: false } && Models.Count > 1 && !IsBusy;
    /// <summary>
    /// 是否允许使用当前配置。
    /// </summary>
    public bool CanUse => SelectedModel is { IsCurrent: false } && !IsBusy;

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
            foreach (var name in new[] { nameof(DetailTitle), nameof(DetailCode), nameof(DetailStations),
                nameof(DetailModules), nameof(DetailSummary), nameof(DetailUpdated), nameof(CanDelete), nameof(CanUse) }) RaisePropertyChanged(name);
        }
    }

    /// <summary>
    /// 当前选中的数据来源。
    /// </summary>
    public TestModelListItem? SelectedSource
    {
        get;
        set { if (SetProperty(ref field, value)) UpdateSource(); }
    }

    /// <summary>
    /// 全部可复制配置模块。
    /// </summary>
    private IReadOnlyList<ModelModuleItem> AllModules => OperationModules.Concat(TestModules).Concat(CommonModules).ToArray();

    /// <summary>
    /// 初始化 TestModelDialogViewModel 实例。
    /// </summary>
    /// <param name="context">应用型号与测试参数上下文。</param>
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
            new ModelModuleItem(ModelCopyModule.Plots, "曲线坐标", "各工位的曲线类型、坐标与关联", OnModuleChanged),
            new ModelModuleItem(ModelCopyModule.Flow, "流程配置", "节点、连线与脚本参数", OnModuleChanged)
        };
        CommonModules = new[]
        {
            new ModelModuleItem(ModelCopyModule.TemplateCsv, "模板配置", "文件说明、数据列和取值绑定", OnModuleChanged)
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
                    _context.Models.AvailableModules(package), info.Id == _context.ActiveModel?.Id, package.TemplateDependencies));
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

    /// <summary>
    /// 进入测试型号创建模式。
    /// </summary>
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

    /// <summary>
    /// 复制当前选中项。
    /// </summary>
    [RelayCommand]
    private void CopySelected()
    {
        if (SelectedModel is null) return;
        StartCreate();
        SelectedSource = SelectedModel;
    }

    /// <summary>
    /// 取消新型号创建并清理输入。
    /// </summary>
    [RelayCommand] private void CancelCreate() { IsCreating = false; Error = ""; }
    /// <summary>
    /// 创建说明区与数据表之间是否保留空行。
    /// </summary>
    [RelayCommand] private void CreateBlank() => SelectedSource = null;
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

    /// <summary>
    /// 在权限模块变化后更新关联状态。
    /// </summary>
    private void OnModuleChanged()
    {
        if (_updatingModules) return;
        var station = OperationModules.Single(item => item.Module == ModelCopyModule.Stations);
        var dependencies = CommonModules.Any(item => item.Module == ModelCopyModule.TemplateCsv && item.IsSelected)
            ? SelectedSource?.TemplateDependencies ?? ModelCopyModule.None : ModelCopyModule.None;
        var required = dependencies.HasFlag(ModelCopyModule.Stations) || TestModules.Any(item => item.IsSelected) || OperationModules.Any(item => item.Module == ModelCopyModule.Devices && item.IsSelected);
        _updatingModules = true;
        try
        {
            station.IsRequired = required; if (required) station.IsSelected = true;
            var spectrum = TestModules.Single(item => item.Module == ModelCopyModule.Spectrum);
            spectrum.IsRequired = dependencies.HasFlag(ModelCopyModule.Spectrum);
            if (spectrum.IsRequired) spectrum.IsSelected = true;
        }
        finally { _updatingModules = false; }
        RaisePropertyChanged(nameof(SelectedCount));
        RaisePropertyChanged(nameof(OperationGroupTitle));
        RaisePropertyChanged(nameof(TestGroupTitle));
        RaisePropertyChanged(nameof(CommonGroupTitle));
    }

    /// <summary>
    /// 根据输入配置创建实例。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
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
    [RelayCommand] private void CancelSwitch() { IsUnsavedOpen = false; _pendingModelId = null; }

    /// <summary>
    /// 执行已确认的型号切换。
    /// </summary>
    /// <param name="saveChanges">是否先保存当前修改。</param>
    /// <returns>表示异步操作完成的任务。</returns>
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

    /// <summary>
    /// 打开删除型号的确认提示。
    /// </summary>
    [RelayCommand] private void AskDelete() { if (CanDelete) IsDeleteConfirmOpen = true; }
    /// <summary>
    /// 取消待执行的型号删除。
    /// </summary>
    [RelayCommand] private void CancelDelete() => IsDeleteConfirmOpen = false;
    /// <summary>
    /// 确认并删除选中的测试型号。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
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

    /// <summary>
    /// 取消型号选择并关闭对话框。
    /// </summary>
    [RelayCommand] private void Close() { Result = false; CloseAction?.Invoke(); }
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
