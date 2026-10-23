using System.Collections.ObjectModel;
using System.Windows;
using BarChip.Flow;
using BarChip.View.Conditions;
using BarChip.View.Services;
using CommunityToolkit.Mvvm.Input;
using System.ComponentModel;
using BarChip.View.Models;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public enum FlowEditorTool { Select, Pan }

public sealed partial class FlowConfigurationViewModel : StationPageViewModel
{
    private readonly AppContext _context;
    private readonly HardwareService? _hardware;
    private StationInfo? _deviceInfo;
    public ObservableCollection<FlowDeviceUseViewModel> DeviceUses { get; } = new();
    public bool HasDeviceUses => DeviceUses.Count > 0;
    private FlowConfiguration? _configuration;
    private FlowNodeViewModel? _selectedNode;
    private FlowConnectionViewModel? _selectedConnection;
    private FlowActionLibraryItem? _selectedAction;
    private bool _isPropertiesOpen;
    private bool _isLibraryOpen = true;
    private FlowEditorTool _tool;
    private string _search = "";
    private string _status = "拖动左侧 Action 到画布，从节点右侧端口连接到下一节点左侧端口。";
    private long _revision;
    private bool _validating;
    private CancellationTokenSource? _validation;
    public FlowEditorServices Services { get; }
    public ThemeService Theme { get; }
    public ObservableCollection<FlowNodeViewModel> Nodes { get; } = new();
    public ObservableCollection<FlowConnectionViewModel> Connections { get; } = new();
    public ObservableCollection<FlowActionLibraryItem> Actions { get; } = new();
    public ObservableCollection<FlowIssue> Issues { get; } = new();
    public object PendingConnection { get; } = new();
    public IRelayCommand<object?> ConnectCommand { get; }
    public IRelayCommand<FlowPortViewModel> DisconnectCommand { get; }
    public IRelayCommand DeleteCommand { get; }
    public IRelayCommand ClosePropertiesCommand { get; }
    public IRelayCommand TogglePropertiesCommand { get; }
    public IRelayCommand ToggleLibraryCommand { get; }
    public IRelayCommand CloseLibraryCommand { get; }
    public IRelayCommand SelectToolCommand { get; }
    public IRelayCommand TogglePanCommand { get; }
    public IRelayCommand<FlowActionLibraryItem> SelectActionCommand { get; }
    public IAsyncRelayCommand ValidateCommand { get; }
    public FlowConfigurationViewModel(AppContext context, FlowEditorServices services, ThemeService? theme = null, HardwareService? hardware = null) : base(context)
    {
        _context = context; Services = services; Theme = theme ?? new ThemeService(); _hardware = hardware;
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
        SelectActionCommand = new RelayCommand<FlowActionLibraryItem>(item => SelectedAction = item);
        ValidateCommand = new AsyncRelayCommand(ValidateAsync);
        InitializeRunCommands();
        RefreshActions();
    }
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
        }
    }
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
    public bool IsPropertiesOpen { get => _isPropertiesOpen; set => SetProperty(ref _isPropertiesOpen, value); }
    public bool IsLibraryOpen { get => _isLibraryOpen; set => SetProperty(ref _isLibraryOpen, value); }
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
    public bool IsPanTool { get => Tool == FlowEditorTool.Pan; set => Tool = value ? FlowEditorTool.Pan : FlowEditorTool.Select; }
    public bool IsSelectTool => !IsPanTool;
    public bool CanShowProperties => IsSelectTool && SelectedNode is not null;
    public FlowActionLibraryItem? SelectedAction { get => _selectedAction; set => SetProperty(ref _selectedAction, value); }
    public string Search { get => _search; set { if (SetProperty(ref _search, value)) RefreshActions(); } }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public bool IsValidating { get => _validating; private set => SetProperty(ref _validating, value); }
    public bool HasStation => Station is not null;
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
    public double Zoom
    {
        get => _configuration is { Zoom: >= 0.1 and <= 3 } ? _configuration.Zoom : 1;
        set
        {
            if (_configuration is null || !double.IsFinite(value) || Math.Abs(Zoom - value) < 0.00001) return;
            _configuration.Zoom = Math.Clamp(value, 0.1, 3); RaisePropertyChanged(); Changed();
        }
    }
    private void RefreshActions()
    {
        Actions.Clear();
        foreach (var descriptor in Services.Catalog.Actions.Where(a => !a.IsBoundary && (string.IsNullOrWhiteSpace(Search)
                     || a.Name.Contains(Search, StringComparison.OrdinalIgnoreCase) || a.Display.Contains(Search, StringComparison.OrdinalIgnoreCase))))
            Actions.Add(new(descriptor));
    }
    protected override void OnStationChanged(StationCondition? station)
    {
        if (_deviceInfo is not null) PropertyChangedEventManager.RemoveHandler(_deviceInfo, DeviceInfoChanged, "");
        _deviceInfo = station?.Info;
        if (_deviceInfo is not null) PropertyChangedEventManager.AddHandler(_deviceInfo, DeviceInfoChanged, "");
        StopRun();
        _stationEpoch++;
        IsRunPanelOpen = false;
        _validation?.Cancel();
        _revision++;
        _configuration = null;
        SelectedNode = null; SelectedConnection = null; Nodes.Clear(); Connections.Clear(); Issues.Clear();
        if (station is not null)
        {
            _configuration = station.FlowConfiguration ??= FlowConfiguration.CreateEmpty();
            _configuration.Nodes ??= new(); _configuration.Connections ??= new();
            foreach (var node in _configuration.Nodes.Where(n => n is not null))
                Nodes.Add(new(node, Services.Catalog.Find(node.GetActionId()), Changed, Services.Catalog));
            foreach (var edge in _configuration.Connections.Where(e => e is not null))
            {
                var source = Nodes.FirstOrDefault(n => n.Model.Id == edge.SourceId);
                var target = Nodes.FirstOrDefault(n => n.Model.Id == edge.TargetId);
                if (source is not null && target is not null) Connections.Add(new(edge, source.Output, target.Input));
            }
            RefreshPorts();
            foreach (var issue in Services.Catalog.Diagnostics) Issues.Add(new(issue));
        }
        RaisePropertyChanged(nameof(ViewportLocation)); RaisePropertyChanged(nameof(Zoom)); RaisePropertyChanged(nameof(HasStation));
        RunCommand.NotifyCanExecuteChanged();
        Status = station is null ? "请选择工位。" : "";
        RefreshDeviceUses();
    }
    private void DeviceInfoChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(StationInfo.DeviceBindings)) RefreshDeviceUses();
    }
    private void RefreshDeviceUses()
    {
        foreach (var use in DeviceUses) use.Dispose();
        DeviceUses.Clear();
        if (SelectedNode is { } node && Station?.Info is { } info)
            foreach (var request in StationDeviceUsage.Find(node.Model)) DeviceUses.Add(new(request, info.DeviceBindings, _hardware));
        RaisePropertyChanged(nameof(HasDeviceUses));
    }
    private void Changed()
    {
        RefreshDeviceUses();
        _revision++;
        if (Station is { } station) _context.NotifyStationConfigurationChanged(station.Id);
        Issues.Clear();
        Status = "";
    }
    public FlowNodeViewModel? AddAction(FlowActionDescriptor descriptor, Point location)
    {
        if (_configuration is null || IsPanTool || descriptor.IsBoundary) return null;
        var model = descriptor.CreateNode(location.X, location.Y);
        var node = new FlowNodeViewModel(model, descriptor, Changed);
        _configuration.Nodes.Add(model); Nodes.Add(node); SelectedNode = node; Changed();
        return node;
    }
    public bool Connect(FlowPortViewModel first, FlowPortViewModel second)
    {
        if (_configuration is null || IsPanTool) return false;
        if (first.IsInput == second.IsInput) { Status = "请连接输出端口与输入端口。"; return false; }
        var source = first.IsInput ? second : first;
        var target = first.IsInput ? first : second;
        var error = FlowValidator.ConnectionError(_configuration, source.Node.Model.Id, target.Node.Model.Id);
        if (error is not null) { Status = error; return false; }
        var model = new FlowConnection { SourceId = source.Node.Model.Id, TargetId = target.Node.Model.Id };
        _configuration.Connections.Add(model); Connections.Add(new(model, source, target)); RefreshPorts(); Changed(); return true;
    }
    public bool Reconnect(FlowConnectionViewModel connection, bool sourceEnd, FlowPortViewModel? port)
    {
        if (_configuration is null || IsPanTool || !Connections.Contains(connection)) return false;
        if (port is null || !Nodes.Contains(port.Node)) { Status = "未选择新节点，保留原连接。"; return false; }
        if (port.IsInput == sourceEnd) { Status = "起点需要输出端口，终点需要输入端口；原连接已保留。"; return false; }
        var source = sourceEnd ? port : connection.Source;
        var target = sourceEnd ? connection.Target : port;
        var error = FlowValidator.ConnectionError(_configuration, source.Node.Model.Id, target.Node.Model.Id, connection.Model);
        if (error is not null) { Status = $"{error} 原连接已保留。"; return false; }
        if (source == connection.Source && target == connection.Target) return true;
        // 校验成功后一次性替换，拖动预览及取消不会修改保存模型。
        connection.Model.SourceId = source.Node.Model.Id; connection.Model.TargetId = target.Node.Model.Id;
        connection.SetEndpoints(source, target); RefreshPorts(); Changed();
        SelectedConnection = connection;
        return true;
    }
    private void RefreshPorts()
    {
        foreach (var node in Nodes)
        {
            node.Input.IsConnected = Connections.Any(e => ReferenceEquals(e.Target, node.Input));
            node.Output.IsConnected = Connections.Any(e => ReferenceEquals(e.Source, node.Output));
        }
    }
    public void RemoveConnection(FlowConnectionViewModel connection)
    {
        _configuration?.Connections.Remove(connection.Model); Connections.Remove(connection);
        if (SelectedConnection == connection) SelectedConnection = null;
        RefreshPorts(); Changed();
    }
    public void DeleteSelection()
    {
        if (IsPanTool) return;
        if (SelectedConnection is { } edge) { RemoveConnection(edge); return; }
        if (SelectedNode is not { IsAction: true } node || _configuration is null) return;
        foreach (var connection in Connections.Where(e => e.Source.Node == node || e.Target.Node == node).ToArray()) RemoveConnection(connection);
        _configuration.Connections.RemoveAll(e => e.SourceId == node.Model.Id || e.TargetId == node.Model.Id);
        _configuration.Nodes.Remove(node.Model); Nodes.Remove(node); SelectedNode = null; Changed();
    }
    public bool ApplyScript(Guid stationId, Guid nodeId, string source)
    {
        if (Station?.Id != stationId) return false;
        var node = Nodes.FirstOrDefault(n => n.Model.Id == nodeId && n.SupportsScript);
        if (node is null) return false;
        node.Script = source; return true;
    }
    public async Task ValidateAsync()
    {
        if (_configuration is null || IsValidating) return;
        var snapshot = _configuration.Clone();
        var revision = _revision;
        using var cancellation = new CancellationTokenSource();
        _validation = cancellation; IsValidating = true;
        try
        {
            var issues = await Task.Run(() => Services.Validator.Validate(snapshot, true, cancellation.Token), cancellation.Token);
            if (_revision != revision) return;
            Issues.Clear(); foreach (var issue in issues) Issues.Add(issue);
            Status = issues.Count == 0 ? "校验通过，可以转换为可执行流程。" : $"发现 {issues.Count} 个问题，点击问题可定位节点。";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (_revision == revision) Status = $"校验失败：{ex.Message}"; }
        finally { IsValidating = false; if (_validation == cancellation) _validation = null; }
    }
}
