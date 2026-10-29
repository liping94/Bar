using Prism.Mvvm;

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Data;
using BarChip.Data;
using BarChip.Data.Abstractions;
using BarChip.Language;
using BarChip.PermissionControl;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Tools.Extension;
using BarChip.View.Views;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;

namespace BarChip.View.ViewModels;

/// <summary>编辑应用原始数据库配置，保存后由下次启动的工厂读取。</summary>
public partial class DataBaseViewModel : BindableBase
{
    private const string Permission = "System.Settings.Database";
    private readonly DatabaseConfigurationFile _file;
    private DatabaseConfigurationSnapshot? _snapshot;
    private JObject? _document, _savedDocument;
    private string? _owner;
    private bool _listening, _busy, _initialized, _imported;
    private string _errorMessage = "", _statusKey = "DbLoading";
    private int _sessionVersion;
    private string _search = "";
    private DatabaseConnectionViewModel? _currentConnection;
    private bool _adding;
    private Action? _closeCreation;

    /// <summary>由容器注入配置文件服务，测试使用隔离路径。</summary>
    public DataBaseViewModel(DatabaseConfigurationFile file)
    {
        _file = file;
        ConnectionsView = CollectionViewSource.GetDefaultView(Connections);
        ConnectionsView.Filter = item => item is DatabaseConnectionViewModel connection &&
            (connection.Name.Contains(Search, StringComparison.OrdinalIgnoreCase) || connection.ProviderName.Contains(Search, StringComparison.OrdinalIgnoreCase));
    }
    public ObservableCollection<DatabaseConnectionViewModel> Connections { get; } = new();
    public ICollectionView ConnectionsView { get; }
    public string Search
    {
        get => _search;
        set
        {
            if (!SetProperty(ref _search, value ?? "")) return;
            ConnectionsView.Refresh();
            if (CurrentConnection is null || !ConnectionsView.Contains(CurrentConnection))
                CurrentConnection = ConnectionsView.Cast<DatabaseConnectionViewModel>().FirstOrDefault();
            RaisePropertyChanged(nameof(IsListEmpty));
        }
    }
    public DatabaseConnectionViewModel? CurrentConnection
    {
        get => _currentConnection;
        set { if (SetProperty(ref _currentConnection, value)) NotifyState(); }
    }
    public bool HasSelection => CurrentConnection is not null;
    public bool HasConnections => Connections.Count > 0;
    public bool IsListEmpty => ConnectionsView.IsEmpty;
    public bool CanAdd => CanEdit && !_adding;
    public bool CanDelete => CanEdit && HasSelection;
    public string FilePath => _file.FilePath;
    public bool IsBusy { get => _busy; private set { SetProperty(ref _busy, value); NotifyState(); } }
    public bool HasUnsavedChanges => _imported || Connections.Any(c => c.IsDirty) ||
        _document?.GetValue("Database", StringComparison.OrdinalIgnoreCase) is JObject section &&
        section.GetValue("Connections", StringComparison.OrdinalIgnoreCase) is JObject original && original.Count != Connections.Count;
    public bool CanEdit => _initialized && !IsBusy && PermissionSession.Current.CanAccess(Permission);
    public bool CanRead => !IsBusy && PermissionSession.Current.CanAccess(Permission);
    public bool CanImport => CanRead && _snapshot is not null;
    public bool CanSave => CanEdit && HasConnections && _snapshot is not null && (HasUnsavedChanges || _snapshot.Version is null);
    public bool CanRevert => CanRead && _savedDocument is not null && HasUnsavedChanges;
    public string ErrorMessage { get => _errorMessage; private set => SetProperty(ref _errorMessage, value); }
    public string StatusKey { get => _statusKey; private set => SetProperty(ref _statusKey, value); }

    /// <summary>首次进入加载；再次进入保留当前账号的未保存输入。</summary>
    [RelayCommand]
    private async Task LoadedAsync()
    {
        if (!_listening)
        {
            WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current, nameof(PermissionSession.Changed), AccessChanged);
            _listening = true;
        }
        CheckOwner();
        if (!_initialized && CanRead) await ReadCurrentAsync();
    }

    /// <summary>离开页面解除订阅，编辑副本由页面单例保留。</summary>
    [RelayCommand]
    private void Unloaded()
    {
        _closeCreation?.Invoke();
        CancelConfirmation();
        WeakEventManager<PermissionSession, EventArgs>.RemoveHandler(PermissionSession.Current, nameof(PermissionSession.Changed), AccessChanged);
        _listening = false;
    }

    /// <summary>重新读取应用配置，先确认是否放弃未保存输入。</summary>
    [RelayCommand(CanExecute = nameof(CanRead))]
    private async Task ReloadAsync()
    {
        if (CanRead && await ConfirmDiscardAsync()) await ReadCurrentAsync();
    }

    private async Task ReadCurrentAsync()
    {
        if (!CanRead) return;
        var session = _sessionVersion;
        IsBusy = true; ErrorMessage = ""; StatusKey = "DbLoading";
        try
        {
            var snapshot = await _file.ReadAsync();
            if (!SessionValid(session)) return;
            // 明确重新读取后记录最新版本；JSON 损坏时仍可导入修复，并保留现有输入。
            _snapshot = snapshot;
            var document = _file.Parse(snapshot.Text);
            _snapshot = snapshot; _savedDocument = (JObject)document.DeepClone();
            ApplyDocument(document); _imported = false; _initialized = true;
            StatusKey = snapshot.Version is null ? "DbMissingFile" : "DbUnchanged";
        }
        catch (Exception ex) { if (SessionValid(session)) ShowFailure(ex, "DbReadFailed"); }
        finally { IsBusy = false; }
    }

    /// <summary>选择配置文件导入草稿，保存时才写入应用目录。</summary>
    [RelayCommand(CanExecute = nameof(CanImport))]
    private async Task ImportAsync()
    {
        if (!CanImport) return;
        var dialog = new OpenFileDialog { Filter = "JSON (*.json)|*.json", CheckFileExists = true, Multiselect = false };
        if (dialog.ShowDialog() == true && await ConfirmDiscardAsync()) await ImportFileAsync(dialog.FileName);
    }

    /// <summary>读取指定导入文件，失败时保留原有输入。</summary>
    internal async Task ImportFileAsync(string path)
    {
        if (!CanImport) return;
        var session = _sessionVersion; IsBusy = true; ErrorMessage = "";
        try
        {
            var document = _file.Parse(await File.ReadAllTextAsync(path));
            if (!SessionValid(session)) return;
            ApplyDocument(document); _imported = !JToken.DeepEquals(_savedDocument, document); _initialized = true;
            StatusKey = "DbImported";
        }
        catch (Exception ex) { if (SessionValid(session)) ShowFailure(ex, "DbReadFailed"); }
        finally { IsBusy = false; }
    }

    /// <summary>撤销草稿，恢复最近读取或保存的内容。</summary>
    [RelayCommand(CanExecute = nameof(CanRevert))]
    private async Task RevertAsync()
    {
        if (!CanRevert || !await ConfirmAsync(Text("DbRevertPrompt"))) return;
        ApplyDocument((JObject)_savedDocument!.DeepClone()); _imported = false; ErrorMessage = "";
        StatusKey = "DbUnchanged"; NotifyState();
    }

    /// <summary>原子保存并备份，不替换运行中的数据库工厂。</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (!CanSave) return;
        // 逐一验证所有连接，清除搜索并定位首个错误；未完成的草稿绝不写入文件。
        var invalid = Connections.Where(connection => !connection.ValidateForSave()).ToList();
        if (invalid.Count > 0)
        {
            Search = ""; CurrentConnection = invalid[0];
            ErrorMessage = Text("DbFixErrors"); StatusKey = "DbFailed";
            return;
        }
        var session = _sessionVersion; IsBusy = true; ErrorMessage = "";
        try
        {
            var document = BuildDocument();
            var snapshot = await _file.SaveAsync(document, _snapshot!.Version, () =>
            {
                PermissionSession.Current.Demand(Permission);
                if (!SessionValid(session)) throw new UnauthorizedAccessException();
            });
            if (!SessionValid(session)) return;
            _snapshot = snapshot; _savedDocument = (JObject)document.DeepClone();
            ApplyDocument(document); _imported = false; StatusKey = "DbSavedRestart";
        }
        catch (Exception ex) { if (SessionValid(session)) ShowFailure(ex, "DbSaveFailed"); }
        finally { IsBusy = false; }
    }

    /// <summary>保留原字段格式与其它配置节，只同步连接新增、删除及参数修改。</summary>
    internal JObject BuildDocument()
    {
        var document = (JObject)_document!.DeepClone();
        var section = (JObject)document.GetValue("Database", StringComparison.OrdinalIgnoreCase)!;
        var connections = (JObject)section.GetValue("Connections", StringComparison.OrdinalIgnoreCase)!;
        foreach (var property in connections.Properties().Where(p => !Connections.Any(c => c.Name == p.Name)).ToList()) property.Remove();
        foreach (var editor in Connections) connections[editor.Name] = editor.Build();
        var defaultConnection = section.Property("DefaultConnection", StringComparison.OrdinalIgnoreCase);
        if (defaultConnection?.Value.Type == JTokenType.String &&
            !Connections.Any(c => c.Name.Equals((string?)defaultConnection.Value, StringComparison.OrdinalIgnoreCase)))
            defaultConnection.Remove();
        return document;
    }

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private async Task AddAsync()
    {
        if (!CanAdd) return;
        var session = _sessionVersion;
        _adding = true; NotifyState();
        try
        {
            var result = await Dialog.Show<DatabaseConnectionDialogView>(token: "HomePage")
                .Initialize<DatabaseConnectionDialogViewModel>(editor =>
                {
                    editor.Initialize(Connections.Select(c => c.Name));
                    _closeCreation = () => editor.CloseCommand.Execute(null);
                }).GetResultAsync<DatabaseCreationInfo?>();
            if (result is not null && SessionValid(session) && CanEdit) AddConnection(result.Provider, result.Name);
        }
        finally { _closeCreation = null; _adding = false; NotifyState(); }
    }

    /// <summary>只添加编辑草稿；同类型允许多条连接，名称不区分大小写。</summary>
    internal DatabaseConnectionViewModel AddConnection(DatabaseProvider provider, string name)
    {
        PermissionSession.Current.Demand(Permission);
        if (!CanEdit) throw new InvalidOperationException();
        name = name.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 80 || Connections.Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new DatabaseConfigurationException(Text("DbDuplicateName"));
        var editor = DatabaseConnectionViewModel.Create(provider, name);
        editor.Changed += EditorChanged; Connections.Add(editor);
        Search = ""; CurrentConnection = editor; EditorChanged(this, EventArgs.Empty);
        return editor;
    }

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync()
    {
        if (!CanDelete) return;
        var editor = CurrentConnection!;
        if (!await ConfirmAsync(string.Format(Text("DbDeletePrompt"), editor.Name)) || !CanDelete || !Connections.Contains(editor)) return;
        var index = Connections.IndexOf(editor);
        editor.Changed -= EditorChanged; Connections.Remove(editor);
        CurrentConnection = ConnectionsView.Cast<DatabaseConnectionViewModel>().ElementAtOrDefault(Math.Max(0, index - 1))
            ?? ConnectionsView.Cast<DatabaseConnectionViewModel>().FirstOrDefault();
        EditorChanged(this, EventArgs.Empty);
    }

    private void ApplyDocument(JObject document)
    {
        var selectedName = CurrentConnection?.Name;
        foreach (var editor in Connections) editor.Changed -= EditorChanged;
        Connections.Clear(); _document = (JObject)document.DeepClone();
        var section = (JObject)_document.GetValue("Database", StringComparison.OrdinalIgnoreCase)!;
        foreach (var entry in ((JObject)section.GetValue("Connections", StringComparison.OrdinalIgnoreCase)!).Properties())
        {
            var editor = new DatabaseConnectionViewModel(entry.Name, (JObject)entry.Value);
            editor.Changed += EditorChanged; Connections.Add(editor);
        }
        Search = "";
        CurrentConnection = Connections.FirstOrDefault(c => c.Name == selectedName) ?? Connections.FirstOrDefault();
        NotifyState();
    }

    private void EditorChanged(object? sender, EventArgs e) { ErrorMessage = ""; StatusKey = HasUnsavedChanges ? "DbModified" : "DbUnchanged"; NotifyState(); }
    private static string Text(string key) => LangService.Instance.GetValue(key);
    private CancellationTokenSource? _confirmationCancellation;
    /// <summary>等待确认期间禁止修改草稿；离页或切换账号使旧确认失效。</summary>
    private Task<bool> ConfirmDiscardAsync() => HasUnsavedChanges ? ConfirmAsync(Text("DbDiscardPrompt")) : Task.FromResult(true);

    private async Task<bool> ConfirmAsync(string message)
    {
        if (IsBusy) return false;
        var session = _sessionVersion;
        using var cancellation = new CancellationTokenSource();
        _confirmationCancellation = cancellation;
        IsBusy = true;
        try
        {
            return await BarChip.PermissionControl.ViewModels.PermissionConfirmation.ConfirmAsync(
                message, "DatabaseConfirmation", cancellation.Token)
                && !cancellation.IsCancellationRequested && SessionValid(session);
        }
        finally { _confirmationCancellation = null; IsBusy = false; }
    }

    private void CancelConfirmation()
    {
        _confirmationCancellation?.Cancel();
        HandyControl.Controls.Growl.Clear("DatabaseConfirmation");
    }
    private bool SessionValid(int version) => version == _sessionVersion && _owner == AccountInfo.Instance.User?.Id && PermissionSession.Current.CanAccess(Permission);

    private void ShowFailure(Exception ex, string fallback)
    {
        // 原始 I/O 或驱动异常可能包含连接凭据，只展示安全提示。
        ErrorMessage = ex is DatabaseConfigurationConflictException ? Text("DbConflict") : ex is DatabaseConfigurationException ? ex.Message : Text(fallback);
        StatusKey = "DbFailed";
    }

    private void CheckOwner()
    {
        var owner = AccountInfo.Instance.User?.Id;
        if (_owner == owner && PermissionSession.Current.CanAccess(Permission)) return;
        _closeCreation?.Invoke();
        CancelConfirmation();
        _sessionVersion++; _owner = owner;
        foreach (var editor in Connections) editor.Changed -= EditorChanged;
        Connections.Clear(); CurrentConnection = null; Search = "";
        _document = _savedDocument = null; _snapshot = null; _initialized = _imported = false;
        ErrorMessage = ""; StatusKey = "DbLoading"; NotifyState();
    }

    private async void AccessChanged(object? sender, EventArgs e)
    {
        CheckOwner(); NotifyState();
        if (_listening && !_initialized && CanRead) await ReadCurrentAsync();
    }

    private void NotifyState()
    {
        foreach (var name in new[] { nameof(CanRead), nameof(CanImport), nameof(CanEdit), nameof(CanSave), nameof(CanRevert), nameof(HasUnsavedChanges),
            nameof(CanAdd), nameof(CanDelete), nameof(HasSelection), nameof(HasConnections), nameof(IsListEmpty) }) RaisePropertyChanged(name);
        SaveCommand.NotifyCanExecuteChanged(); ImportCommand.NotifyCanExecuteChanged(); ReloadCommand.NotifyCanExecuteChanged(); RevertCommand.NotifyCanExecuteChanged();
        AddCommand.NotifyCanExecuteChanged(); DeleteCommand.NotifyCanExecuteChanged();
    }
}
