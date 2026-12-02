using BarChip.Flow.Configuration;
using BarChip.Flow.Actions;
using BarChip.Flow.Metadata;
using BarChip.Flow.Runtime;
using BarChip.Flow.Scripting;
using BarChip.View.Services.Appearance;
using BarChip.View.Services.Devices;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Models;
using BarChip.View.ViewModels.Flow;
using CommunityToolkit.Mvvm.Input;
using BarChip.PermissionControl;
using FlowEngine;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public partial class FlowConfigurationViewModel : StationPageViewModel
{
    private readonly AppContext _context;
    private readonly FlowActionScope _actionScope;
    private readonly HardwareService? _hardware;
    private StationInfo? _deviceInfo;
    /// <summary>
    /// 节点使用的设备信息。
    /// </summary>
    public ObservableCollection<FlowDeviceUseViewModel> DeviceUses { get; } = new();
    /// <summary>
    /// 是否具有节点使用的设备信息。
    /// </summary>
    public bool HasDeviceUses => DeviceUses.Count > 0;
    private FlowConfiguration? _configuration;
    private FlowNodeViewModel? _selectedNode;
    private FlowConnectionViewModel? _selectedConnection;
    private FlowActionLibraryItemViewModel? _selectedAction;
    private bool _isPropertiesOpen;
    private bool _isLibraryOpen = true;
    private FlowEditorTool _tool;
    private string _search = "";
    private string _status = Language.LangService.Instance.GetValue("UiDragAnActionOntoTheCanvasConnectANode");
    private long _revision;
    private bool _validating;
    private CancellationTokenSource? _validation;
    /// <summary>
    /// 业务服务集合。
    /// </summary>
    public FlowRuntimeServices Services { get; }
    /// <summary>
    /// 主题。
    /// </summary>
    public ThemeService Theme { get; }
    /// <summary>
    /// 流程节点集合。
    /// </summary>
    public ObservableCollection<FlowNodeViewModel> Nodes { get; } = new();
    /// <summary>
    /// 连接配置集合。
    /// </summary>
    public ObservableCollection<FlowConnectionViewModel> Connections { get; } = new();
    /// <summary>
    /// 可用动作集合。
    /// </summary>
    public ObservableCollection<FlowActionLibraryItemViewModel> Actions { get; } = new();
    /// <summary>
    /// 校验问题集合。
    /// </summary>
    public ObservableCollection<FlowIssue> Issues { get; } = new();
    /// <summary>
    /// 尚未提交的流程连接。
    /// </summary>
    public object PendingConnection { get; } = new();
    /// <summary>
    /// 建立设备连接命令。
    /// </summary>
    public IRelayCommand<object?> ConnectCommand { get; }
    /// <summary>
    /// 断开设备连接命令。
    /// </summary>
    public IRelayCommand<FlowPortViewModel> DisconnectCommand { get; }
    /// <summary>
    /// 删除选中项命令。
    /// </summary>
    public IRelayCommand DeleteCommand { get; }
    /// <summary>
    /// 关闭属性面板命令。
    /// </summary>
    public IRelayCommand ClosePropertiesCommand { get; }
    /// <summary>
    /// 切换属性面板的显示状态命令。
    /// </summary>
    public IRelayCommand TogglePropertiesCommand { get; }
    /// <summary>
    /// 切换动作库的显示状态命令。
    /// </summary>
    public IRelayCommand ToggleLibraryCommand { get; }
    /// <summary>
    /// 关闭动作库命令。
    /// </summary>
    public IRelayCommand CloseLibraryCommand { get; }
    /// <summary>
    /// 切换选择工具命令。
    /// </summary>
    public IRelayCommand SelectToolCommand { get; }
    /// <summary>
    /// 切换画布平移工具命令。
    /// </summary>
    public IRelayCommand TogglePanCommand { get; }
    /// <summary>
    /// 选择流程动作命令。
    /// </summary>
    public IRelayCommand<FlowActionLibraryItemViewModel> SelectActionCommand { get; }
    /// <summary>
    /// 执行配置校验命令。
    /// </summary>
    public IAsyncRelayCommand ValidateCommand { get; }
    /// <summary>
    /// 初始化 FlowConfigurationViewModel 实例。
    /// </summary>
    /// <param name="context">应用型号与测试参数上下文。</param>
    /// <param name="services">业务服务集合。</param>
    /// <param name="theme">主题。</param>
    /// <param name="hardware">硬件访问服务。</param>
    public FlowConfigurationViewModel(AppContext context, FlowRuntimeServices services, ThemeService? theme = null, HardwareService? hardware = null)
        : this(context, services, theme, hardware, FlowActionScope.Station) { }

    protected FlowConfigurationViewModel(AppContext context, FlowRuntimeServices services, ThemeService? theme,
        HardwareService? hardware, FlowActionScope actionScope) : base(context)
    {
        _context = context; Services = services; Theme = theme ?? new ThemeService(); _hardware = hardware;
        _actionScope = actionScope;
        ConnectCommand = new RelayCommand<object?>(pair =>
        {
            if (pair is ValueTuple<object, object> connection
                && connection.Item1 is FlowPortViewModel source && connection.Item2 is FlowPortViewModel target)
                Connect(source, target);
        });
        DisconnectCommand = new RelayCommand<FlowPortViewModel>(port =>
        {
            if (port is null || IsPanTool) return;
            foreach (var edge in Connections.Where(e => ReferenceEquals(e.Source, port) || ReferenceEquals(e.Target, port)).ToArray()) RemoveConnection(edge);
        });
        DeleteCommand = new RelayCommand(DeleteSelection, () => !IsPanTool && (SelectedConnection is not null || SelectedNode?.IsAction == true));
        ClosePropertiesCommand = new RelayCommand(() => IsPropertiesOpen = false);
        TogglePropertiesCommand = new RelayCommand(() => IsPropertiesOpen = !IsPropertiesOpen, () => !IsPanTool && SelectedNode is not null);
        ToggleLibraryCommand = new RelayCommand(() => IsLibraryOpen = !IsLibraryOpen);
        CloseLibraryCommand = new RelayCommand(() => IsLibraryOpen = false);
        SelectToolCommand = new RelayCommand(() => { Tool = FlowEditorTool.Select; RaisePropertyChanged(nameof(IsSelectTool)); });
        TogglePanCommand = new RelayCommand(() => Tool = IsPanTool ? FlowEditorTool.Select : FlowEditorTool.Pan);
        SelectActionCommand = new RelayCommand<FlowActionLibraryItemViewModel>(item => SelectedAction = item);
        ValidateCommand = new AsyncRelayCommand(ValidateAsync);
        InitializeRunCommands();
        WeakEventManager<AppContext, EventArgs>.AddHandler(context, nameof(context.StationParticipationChanged), OnStationParticipationChanged);
        RefreshActions();
    }
    /// <summary>
    /// 当前选中的流程节点。
    /// </summary>
    public FlowNodeViewModel? SelectedNode
    {
        get => _selectedNode;
        set
        {
            if (value is not null && IsPanTool) return;
            if (!SetProperty(ref _selectedNode, value)) return;
            if (value is not null) SelectedConnection = null;
            IsPropertiesOpen = value is not null;
            DeleteCommand.NotifyCanExecuteChanged(); TogglePropertiesCommand.NotifyCanExecuteChanged(); RaisePropertyChanged(nameof(CanShowProperties));
            RefreshDeviceUses();
            RefreshSignalChoices();
        }
    }
    /// <summary>
    /// 当前选中的通信连接。
    /// </summary>
    public FlowConnectionViewModel? SelectedConnection
    {
        get => _selectedConnection;
        set
        {
            if (value is not null && IsPanTool) return;
            if (!SetProperty(ref _selectedConnection, value)) return;
            if (value is not null) SelectedNode = null;
            DeleteCommand.NotifyCanExecuteChanged();
        }
    }
    /// <summary>
    /// 属性面板是否打开。
    /// </summary>
    public bool IsPropertiesOpen { get => _isPropertiesOpen; set => SetProperty(ref _isPropertiesOpen, value); }
    /// <summary>
    /// 动作库是否打开。
    /// </summary>
    public bool IsLibraryOpen { get => _isLibraryOpen; set => SetProperty(ref _isLibraryOpen, value); }
    /// <summary>
    /// 当前编辑工具。
    /// </summary>
    public FlowEditorTool Tool
    {
        get => _tool;
        set
        {
            if (!SetProperty(ref _tool, value)) return;
            if (IsPanTool) { SelectedNode = null; SelectedConnection = null; IsPropertiesOpen = false; }
            RaisePropertyChanged(nameof(IsPanTool)); RaisePropertyChanged(nameof(IsSelectTool)); RaisePropertyChanged(nameof(CanShowProperties));
            DeleteCommand.NotifyCanExecuteChanged(); TogglePropertiesCommand.NotifyCanExecuteChanged();
        }
    }
    /// <summary>
    /// 是否启用平移工具。
    /// </summary>
    public bool IsPanTool { get => Tool == FlowEditorTool.Pan; set => Tool = value ? FlowEditorTool.Pan : FlowEditorTool.Select; }
    /// <summary>
    /// 是否启用选择工具。
    /// </summary>
    public bool IsSelectTool => !IsPanTool;
    /// <summary>
    /// 是否允许显示属性面板。
    /// </summary>
    public bool CanShowProperties => IsSelectTool && SelectedNode is not null;
    /// <summary>
    /// 当前选中的流程动作。
    /// </summary>
    public FlowActionLibraryItemViewModel? SelectedAction { get => _selectedAction; set => SetProperty(ref _selectedAction, value); }
    /// <summary>
    /// 搜索文本。
    /// </summary>
    public string Search { get => _search; set { if (SetProperty(ref _search, value)) RefreshActions(); } }
    /// <summary>
    /// 状态说明。
    /// </summary>
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    /// <summary>
    /// 是否正在执行校验。
    /// </summary>
    public bool IsValidating { get => _validating; private set => SetProperty(ref _validating, value); }
    /// <summary>
    /// 是否具有工位。
    /// </summary>
    public bool HasConfiguration => _configuration is not null;
    public long ConfigurationVersion => _configurationVersion;
    protected long EditRevision => _revision;
    public bool IsPreflight => _actionScope == FlowActionScope.Preflight;
    public string PermissionCode => IsPreflight ? ApplicationPermissions.ProductionPreflight : ApplicationPermissions.StationFlow;
    [Language.LocalizedProperty]
    public string TrialRunToolTip => Language.LangService.Instance.GetValue(
        IsPreflight ? "UiTrialRunPreflight" : "UiTrialRunThisStationRealHardware");
    /// <summary>
    /// 画布视口位置。
    /// </summary>
    public Point ViewportLocation
    {
        get => new(_configuration?.ViewportX ?? 0, _configuration?.ViewportY ?? 0);
        set
        {
            if (_configuration is null || ViewportLocation == value || !double.IsFinite(value.X) || !double.IsFinite(value.Y)) return;
            _configuration.ViewportX = value.X; _configuration.ViewportY = value.Y;
            RaisePropertyChanged(); Changed();
        }
    }
    /// <summary>
    /// 画布缩放比例。
    /// </summary>
    public double Zoom
    {
        get => _configuration is { Zoom: >= 0.1 and <= 3 } ? _configuration.Zoom : 1;
        set
        {
            if (_configuration is null || !double.IsFinite(value) || Math.Abs(Zoom - value) < 0.00001) return;
            _configuration.Zoom = Math.Clamp(value, 0.1, 3); RaisePropertyChanged(); Changed();
        }
    }
    /// <summary>
    /// 刷新可用动作集合。
    /// </summary>
    private void RefreshActions()
    {
        var search = Search.Trim();
        Actions.Clear();
        // 名称来自特性，与 C# 类名不同；同时匹配稳定 Id、类名及界面当前语言的文案。
        foreach (var descriptor in Services.Catalog.Actions.Where(a => !a.IsBoundary && a.SupportsScope(_actionScope) && (search.Length == 0
                     || a.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                     || a.Display.Contains(search, StringComparison.OrdinalIgnoreCase)
                     || a.Id.Contains(search, StringComparison.OrdinalIgnoreCase)
                     || a.ActionType.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                     || Language.LangService.Instance.TranslateDisplay(a.Name).Contains(search, StringComparison.OrdinalIgnoreCase)
                     || Language.LangService.Instance.TranslateDisplay(a.Display).Contains(search, StringComparison.OrdinalIgnoreCase))))
            Actions.Add(new(descriptor));
    }
    /// <summary>
    /// 在工位切换后加载该工位的配置。
    /// </summary>
    /// <param name="station">工位。</param>
    protected override void OnStationChanged(StationCondition? station)
    {
        if (_deviceInfo is not null) PropertyChangedEventManager.RemoveHandler(_deviceInfo, DeviceInfoChanged, "");
        _deviceInfo = station?.Info;
        if (_deviceInfo is not null) PropertyChangedEventManager.AddHandler(_deviceInfo, DeviceInfoChanged, "");
        LoadConfiguration(station is not null ? station.FlowConfiguration ??= FlowConfiguration.CreateEmpty() : null);
    }

    public override void OnNavigatedTo(NavigationContext navigationContext)
    {
        if (IsPreflight) LoadCurrentPreflight();
        else base.OnNavigatedTo(navigationContext);
    }

    protected void LoadCurrentPreflight()
    {
        var graph = _context.Condition?.PreflightFlow;
        if (!ReferenceEquals(graph, _configuration)) LoadConfiguration(graph);
        else RunCommand.NotifyCanExecuteChanged();
    }

    public override void OnNavigatedFrom(NavigationContext navigationContext) => StopRun();

    private void LoadConfiguration(FlowConfiguration? configuration)
    {
        StopRun();
        _configurationVersion++;
        RaisePropertyChanged(nameof(ConfigurationVersion));
        RaisePropertyChanged(nameof(CanLocateRunSteps));
        IsRunPanelOpen = false;
        _validation?.Cancel();
        _revision++;
        _configuration = configuration;
        SelectedNode = null; SelectedConnection = null; Nodes.Clear(); Connections.Clear(); Issues.Clear();
        if (_configuration is not null)
        {
            _configuration.Nodes ??= new(); _configuration.Connections ??= new();
            foreach (var node in _configuration.Nodes.Where(n => n is not null))
                Nodes.Add(new(node, Services.Catalog.Find(node.GetActionId()), Changed, Services.Catalog, _actionScope));
            foreach (var edge in _configuration.Connections.Where(e => e is not null))
            {
                var source = Nodes.FirstOrDefault(n => n.Model.Id == edge.SourceId);
                var target = Nodes.FirstOrDefault(n => n.Model.Id == edge.TargetId);
                if (source is not null && target is not null) Connections.Add(new(edge, source.OutputFor(edge.SourceOutput), target.Input));
            }
            RefreshPorts();
            RefreshSignalChoices();
            if (Services.Catalog.Diagnostics.Count > 0) Issues.Add(new(ActionCatalog.LoadErrorMessage));
        }
        RaisePropertyChanged(nameof(ViewportLocation)); RaisePropertyChanged(nameof(Zoom)); RaisePropertyChanged(nameof(HasConfiguration));
        RunCommand.NotifyCanExecuteChanged();
        Status = configuration is null && !IsPreflight ? Language.LangService.Instance.GetValue("UiSelectAStation") : "";
        RefreshDeviceUses();
    }
    /// <summary>
    /// 在设备信息变化后刷新流程节点的设备提示。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="args">事件参数。</param>
    private void DeviceInfoChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(StationInfo.DeviceBindings)) RefreshDeviceUses();
    }
    /// <summary>
    /// 刷新节点使用的设备信息。
    /// </summary>
    private void RefreshDeviceUses()
    {
        foreach (var use in DeviceUses) use.Dispose();
        DeviceUses.Clear();
        if (SelectedNode is { } node && Station?.Info is { } info)
            foreach (var request in StationDeviceUsage.Find(node.Model)) DeviceUses.Add(new(request, info.DeviceBindings, _hardware));
        RaisePropertyChanged(nameof(HasDeviceUses));
    }
    /// <summary>
    /// 在配置变化后同步关联状态。
    /// </summary>
    private void Changed()
    {
        RefreshDeviceUses();
        RefreshSignalChoices();
        _revision++;
        if (Station is { } station)
        {
            station.NotifyFlowNodesChanged();
            _context.NotifyStationConfigurationChanged(station.Id);
        }
        else if (IsPreflight && ReferenceEquals(_configuration, _context.Condition?.PreflightFlow))
            _context.NotifyPreflightConfigurationChanged();
        Issues.Clear();
        Status = "";
    }
    /// <summary>
    /// 添加流程动作。
    /// </summary>
    /// <param name="descriptor">类型或设备的元数据描述。</param>
    /// <param name="location">节点在画布中的位置。</param>
    /// <returns>创建的流程节点；无法添加时为 null。</returns>
    public FlowNodeViewModel? AddAction(FlowActionDescriptor descriptor, Point location)
    {
        if (_configuration is null || IsPanTool || descriptor.IsBoundary || !descriptor.SupportsScope(_actionScope)) return null;
        var model = descriptor.CreateNode(location.X, location.Y);
        var node = new FlowNodeViewModel(model, descriptor, Changed, Services.Catalog, _actionScope);
        _configuration.Nodes.Add(model); Nodes.Add(node); SelectedNode = node; Changed();
        return node;
    }
    /// <summary>
    /// 校验端口后在两个流程节点间建立连接。
    /// </summary>
    /// <param name="first">第一个连接端口。</param>
    /// <param name="second">第二个连接端口。</param>
    /// <returns>校验端口后在两个流程节点间建立连接是否成功。</returns>
    public bool Connect(FlowPortViewModel first, FlowPortViewModel second)
    {
        if (_configuration is null || IsPanTool) return false;
        if (first.IsInput == second.IsInput) { Status = Language.LangService.Instance.GetValue("UiConnectAnOutputPortToAnInputPort"); return false; }
        var source = first.IsInput ? second : first;
        var target = first.IsInput ? first : second;
        var error = FlowValidator.ConnectionError(_configuration, source.Node.Model.Id, target.Node.Model.Id, output: source.Output);
        if (error is not null) { Status = error; return false; }
        var model = new FlowConnection { SourceId = source.Node.Model.Id, SourceOutput = source.Output, TargetId = target.Node.Model.Id };
        _configuration.Connections.Add(model); Connections.Add(new(model, source, target)); RefreshPorts(); Changed(); return true;
    }
    /// <summary>
    /// 将已有流程连接改接到新的端口。
    /// </summary>
    /// <param name="connection">通信连接。</param>
    /// <param name="sourceEnd">是否操作连线起点。</param>
    /// <param name="port">通信端口。</param>
    /// <returns>将已有流程连接改接到新的端口是否成功。</returns>
    public bool Reconnect(FlowConnectionViewModel connection, bool sourceEnd, FlowPortViewModel? port)
    {
        if (_configuration is null || IsPanTool || !Connections.Contains(connection)) return false;
        if (port is null || !Nodes.Contains(port.Node)) { Status = Language.LangService.Instance.GetValue("UiNoNewNodeSelectedOriginalConnectionRetained"); return false; }
        if (port.IsInput == sourceEnd) { Status = Language.LangService.Instance.GetValue("UiStartRequiresAnOutputPortAndEndRequiresAn"); return false; }
        var source = sourceEnd ? port : connection.Source;
        var target = sourceEnd ? connection.Target : port;
        var error = FlowValidator.ConnectionError(_configuration, source.Node.Model.Id, target.Node.Model.Id, connection.Model, source.Output);
        if (error is not null) { Status = Language.LangService.Instance.Format("Ui0OriginalConnectionRetained", error); return false; }
        if (source == connection.Source && target == connection.Target) return true;
        // 校验成功后一次性替换，拖动预览及取消不会修改保存模型。
        connection.Model.SourceId = source.Node.Model.Id; connection.Model.TargetId = target.Node.Model.Id;
        connection.Model.SourceOutput = source.Output;
        connection.SetEndpoints(source, target); RefreshPorts(); Changed();
        SelectedConnection = connection;
        return true;
    }
    /// <summary>
    /// 刷新连接端口集合。
    /// </summary>
    private void RefreshPorts()
    {
        foreach (var node in Nodes)
        {
            node.Input.IsConnected = Connections.Any(e => ReferenceEquals(e.Target, node.Input));
            foreach (var output in node.Outputs) output.IsConnected = Connections.Any(e => ReferenceEquals(e.Source, output));
        }
    }

    private void OnStationParticipationChanged(object? sender, EventArgs e)
    {
        RefreshSignalChoices();
        RunCommand.NotifyCanExecuteChanged();
    }

    private void RefreshSignalChoices()
    {
        foreach (var parameter in Nodes.SelectMany(n => n.Parameters).Where(p => p.Descriptor.Metadata.OptionsSource == "flow.signals"))
        {
            parameter.ChoiceProvider = BuildSignalChoices;
            parameter.RefreshChoices();
        }
    }

    private IReadOnlyList<KeyValuePair<string, string>> BuildSignalChoices()
    {
        var result = new List<KeyValuePair<string, string>>();
        var stations = _context.EnabledStations;
        if (Station is { } current && !_context.IsStationEnabled(current)) stations = stations.Append(current);
        foreach (var station in stations)
        foreach (var node in station.FlowConfiguration?.Nodes ?? new())
        {
            if (node.GetActionId() != WaitSignalAction.Id) continue;
            var name = node.Parameters.GetValueOrDefault(nameof(WaitSignalAction.SignalName))?.Trim();
            if (string.IsNullOrEmpty(name)) continue;
            result.Add(new(new FlowSignalAddress(station.Id, name).ToString(), $"{station.Info?.Description ?? station.Id.ToString()} / {name}"));
        }
        return result.DistinctBy(p => p.Key).ToArray();
    }
    /// <summary>
    /// 移除通信连接。
    /// </summary>
    /// <param name="connection">通信连接。</param>
    public void RemoveConnection(FlowConnectionViewModel connection)
    {
        _configuration?.Connections.Remove(connection.Model); Connections.Remove(connection);
        if (SelectedConnection == connection) SelectedConnection = null;
        RefreshPorts(); Changed();
    }
    /// <summary>
    /// 删除当前选择。
    /// </summary>
    public void DeleteSelection()
    {
        if (IsPanTool) return;
        if (SelectedConnection is { } edge) { RemoveConnection(edge); return; }
        if (SelectedNode is not { IsAction: true } node || _configuration is null) return;
        foreach (var connection in Connections.Where(e => e.Source.Node == node || e.Target.Node == node).ToArray()) RemoveConnection(connection);
        _configuration.Connections.RemoveAll(e => e.SourceId == node.Model.Id || e.TargetId == node.Model.Id);
        _configuration.Nodes.Remove(node.Model); Nodes.Remove(node); SelectedNode = null; Changed();
    }
    /// <summary>
    /// 应用节点使用的 C# 脚本文本。
    /// </summary>
    /// <param name="configurationVersion">打开脚本时的画布版本。</param>
    /// <param name="nodeId">流程节点标识。</param>
    /// <param name="source">数据来源。</param>
    /// <returns>应用节点使用的 C# 脚本文本是否成功。</returns>
    public bool ApplyScript(long configurationVersion, Guid nodeId, string source)
    {
        if (!HasConfiguration || ConfigurationVersion != configurationVersion) return false;
        var node = Nodes.FirstOrDefault(n => n.Model.Id == nodeId && n.SupportsScript);
        if (node is null) return false;
        node.Script = source; return true;
    }
    /// <summary>
    /// 检查配置的内容和引用是否有效。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task ValidateAsync()
    {
        if (_configuration is null || IsValidating) return;
        var snapshot = _configuration.Clone();
        var revision = _revision;
        using var cancellation = new CancellationTokenSource();
        _validation = cancellation; IsValidating = true;
        try
        {
            var issues = await Task.Run(() => Services.Validator.Validate(snapshot, true, cancellation.Token, _actionScope), cancellation.Token);
            ReportValidationIssues(revision, issues);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (_revision == revision) Status = Language.LangService.Instance.Format("UiValidationFailed0", Language.LangService.Instance.TranslateMessage(ex.Message)); }
        finally { IsValidating = false; if (_validation == cancellation) _validation = null; }
    }

    protected void ReportValidationIssues(long revision, IReadOnlyList<FlowIssue> issues)
    {
        if (_revision != revision) return;
        Issues.Clear();
        foreach (var issue in issues) Issues.Add(issue);
        Status = issues.Count == 0 ? Language.LangService.Instance.GetValue("UiValidationPassedTheFlowIsReadyToRun")
            : Language.LangService.Instance.Format("Ui0IssuesFoundClickAnIssueToLocateIts", issues.Count);
    }
}
