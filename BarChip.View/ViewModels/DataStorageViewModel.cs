using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using BarChip.Common.Models;
using BarChip.Flow.Operation;
using BarChip.Language;
using BarChip.PermissionControl;
using BarChip.Share.Localization;
using BarChip.Share.Services;
using BarChip.View.Store;
using BarChip.View.ViewModels.DataStorage;
using BarChip.View.Views;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Tools.Extension;
using AppContext = BarChip.View.Store.AppContext;
using Forms = System.Windows.Forms;

namespace BarChip.View.ViewModels;

public sealed partial class DataStorageViewModel : LocalizedBindableBase
{
    private readonly AppContext _context;
    private readonly ProductionResultStore _resultStore;
    private readonly INotificationService _notifications;
    private DataStorageSettings? _saved;
    private FilePathTemplateDialogViewModel? _activePathEditor;

    public DataStorageViewModel(AppContext context, ProductionResultStore resultStore, INotificationService notifications)
    {
        _context = context;
        _resultStore = resultStore;
        _notifications = notifications;
        PathTemplates.CollectionChanged += (_, _) => RaisePropertyChanged(nameof(IsPathTemplatesEmpty));
        WeakEventManager<DataStorageSettingsStore, DataStorageSettingsChangedEventArgs>.AddHandler(
            context.DataStorage, nameof(DataStorageSettingsStore.SettingsSaved), OnSettingsSaved);
    }

    public ObservableCollection<FilePathEntryRowViewModel> PathTemplates { get; } = new();

    public FilePathEntryRowViewModel? SelectedPathTemplate
    {
        get;
        set => SetProperty(ref field, value);
    }

    public bool IsPathTemplatesEmpty => PathTemplates.Count == 0;

    public bool CanEdit
    {
        get;
        private set
        {
            if (SetProperty(ref field, value)) SaveCommand.NotifyCanExecuteChanged();
        }
    }

    public bool LoadFailed { get; private set => SetProperty(ref field, value); }

    public string LocalPath
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                RaisePropertyChanged(nameof(LocalPathError));
                SaveCommand.NotifyCanExecuteChanged();
            }
        }
    } = "";

    public bool ServerEnabled
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                RaisePropertyChanged(nameof(ServerPathError));
                SaveCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string ServerPath
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                RaisePropertyChanged(nameof(ServerPathError));
                SaveCommand.NotifyCanExecuteChanged();
            }
        }
    } = "";

    public string RetentionDays
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                RaisePropertyChanged(nameof(RetentionDaysError));
                SaveCommand.NotifyCanExecuteChanged();
            }
        }
    } = DataStorageSettings.DefaultProductionRetentionDays.ToString(CultureInfo.InvariantCulture);

    [LocalizedProperty]
    public string LocalPathError => _saved is null ? "" : PathError(LocalPath);

    [LocalizedProperty]
    public string ServerPathError => ServerEnabled ? PathError(ServerPath) : "";

    [LocalizedProperty]
    public string RetentionDaysError => _saved is null || TryParseRetentionDays(RetentionDays, out _)
        ? ""
        : LangService.Instance.GetValue("DataStorageRetentionDaysInvalid");

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (!HasAccess()) return;
        // 每次进入页面同步最新保存的配置（可能已在良率统计弹窗中调整）。
        if (_saved is not null)
        {
            try
            {
                var latest = await _context.DataStorage.ReadAsync();
                if (latest != _saved) Apply(latest);
            }
            catch { /* 已加载草稿时静默忽略同步读取异常。 */ }
            return;
        }

        LoadFailed = false;
        try
        {
            Apply(await _context.DataStorage.ReadAsync());
            CanEdit = true;
        }
        catch (Exception ex)
        {
            LoadFailed = true;
            Serilog.Log.Error(ex, "读取数据存储配置失败");
            _notifications.Error(LangService.Instance.Format("UiLoadFailed0", ex.Message));
        }
    }

    private bool CanSave()
        => CanEdit && _saved is not null
           && TryParseRetentionDays(RetentionDays, out _)
           && Draft() != _saved
           && LocalPathError.Length == 0 && ServerPathError.Length == 0
           && FilePathTemplateEngine.ValidateEntries(Draft().PathTemplates);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (!CanSave() || !HasAccess()) return;

        var previousDays = _saved?.ProductionRetentionDays ?? DataStorageSettings.DefaultProductionRetentionDays;
        CanEdit = false;
        try
        {
            var saved = await _context.DataStorage.SaveAsync(Draft());
            Apply(saved);
            _notifications.Success(LangService.Instance.GetValue("UiSavedSuccessfully"));

            var shortened = saved.ProductionRetentionDays > 0
                && (previousDays == 0 || saved.ProductionRetentionDays < previousDays);
            if (shortened)
            {
                var confirm = LangService.Instance.Format("DataStorageRetentionConfirmPurge", saved.ProductionRetentionDays);
                if (await _notifications.ConfirmAsync(confirm))
                {
                    var purge = await _resultStore.PurgeExpiredAsync(saved.ProductionRetentionDays);
                    Serilog.Log.Information("已按保留策略({RetentionDays} 天)清理过期生产记录：{DeletedRuns} 轮，{DeletedResults} 条工位结果",
                        saved.ProductionRetentionDays, purge.DeletedRuns, purge.DeletedResults);
                    _notifications.Success(LangService.Instance.Format("DataStoragePurgeCompleted", purge.DeletedRuns, purge.DeletedResults));
                }
            }
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "保存数据存储配置失败");
            _notifications.Error(LangService.Instance.GetValue("TcSaveFailed"));
        }
        finally
        {
            CanEdit = true;
        }
    }

    [RelayCommand]
    private void BrowseLocalPath()
    {
        if (CanEdit && HasAccess() && SelectFolder(LocalPath, "DataStorageLocalPath") is { } path)
            LocalPath = path;
    }

    [RelayCommand]
    private void BrowseServerPath()
    {
        if (CanEdit && HasAccess() && ServerEnabled && SelectFolder(ServerPath, "DataStorageServerPath") is { } path)
            ServerPath = path;
    }

    [RelayCommand]
    private Task AddPathTemplateAsync() => ShowPathEditorAsync(null);

    [RelayCommand]
    private Task EditPathTemplateAsync(FilePathEntryRowViewModel? row)
        => row is not null && PathTemplates.Contains(row) ? ShowPathEditorAsync(row) : Task.CompletedTask;

    [RelayCommand]
    private async Task DeletePathTemplateAsync(FilePathEntryRowViewModel? row)
    {
        if (!CanEdit || !HasAccess() || row is null || !PathTemplates.Contains(row)) return;
        var confirm = LangService.Instance.Format("PathTplDeleteConfirm0", row.Key);
        if (!await _notifications.ConfirmAsync(confirm)) return;
        if (!CanEdit || !HasAccess() || !PathTemplates.Contains(row)) return;

        var index = PathTemplates.IndexOf(row);
        PathTemplates.Remove(row);
        if (ReferenceEquals(SelectedPathTemplate, row))
            SelectedPathTemplate = index < PathTemplates.Count ? PathTemplates[index] : PathTemplates.LastOrDefault();
        SaveCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void CancelPathEditor()
    {
        var editor = _activePathEditor;
        _activePathEditor = null;
        if (editor is null) return;
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => editor.CancelCommand.Execute(null)));
    }

    private async Task ShowPathEditorAsync(FilePathEntryRowViewModel? row)
    {
        if (!CanEdit || !HasAccess() || _activePathEditor is not null) return;

        var otherKeys = PathTemplates
            .Where(item => !ReferenceEquals(item, row))
            .Select(item => item.Key)
            .ToArray();

        var editor = new FilePathTemplateDialogViewModel(_notifications);
        editor.Initialize(row?.ToEntry(), otherKeys, Draft(), isEdit: row is not null);
        _activePathEditor = editor;

        try
        {
            var dialog = new FilePathTemplateDialogView { DataContext = editor };
            if (await Dialog.Show(dialog, "HomePage").GetResultAsync<bool>()
                && ReferenceEquals(_activePathEditor, editor)
                && CanEdit)
            {
                var updated = editor.BuildEntry();
                if (row is null)
                {
                    var created = new FilePathEntryRowViewModel(updated);
                    PathTemplates.Add(created);
                    SelectedPathTemplate = created;
                }
                else if (PathTemplates.Contains(row))
                {
                    row.UpdateFrom(updated);
                    SelectedPathTemplate = row;
                }
                SaveCommand.NotifyCanExecuteChanged();
            }
        }
        finally
        {
            if (ReferenceEquals(_activePathEditor, editor))
                _activePathEditor = null;
        }
    }

    private void OnSettingsSaved(object? sender, DataStorageSettingsChangedEventArgs args)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess()) Apply(args.Settings);
        else if (!dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(new Action(() => Apply(args.Settings)));
    }

    private string? SelectFolder(string currentPath, string titleKey)
    {
        try
        {
            using var dialog = new Forms.FolderBrowserDialog
            {
                Description = LangService.Instance.GetValue(titleKey),
                UseDescriptionForTitle = true,
                SelectedPath = DataStorageSettingsStore.NormalizeDirectory(currentPath) ?? ""
            };
            var result = Application.Current?.MainWindow is { } window
                ? dialog.ShowDialog(new FolderDialogOwner(new WindowInteropHelper(window).Handle))
                : dialog.ShowDialog();
            return result == Forms.DialogResult.OK ? dialog.SelectedPath : null;
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "打开目录选择对话框失败");
            _notifications.Error(LangService.Instance.GetValue("DataStorageBrowseFailed"));
            return null;
        }
    }

    private sealed class FolderDialogOwner(IntPtr handle) : Forms.IWin32Window
    {
        public IntPtr Handle => handle;
    }

    private void Apply(DataStorageSettings settings)
    {
        _saved = settings;
        LocalPath = settings.LocalPath;
        ServerPath = settings.ServerPath;
        ServerEnabled = settings.ServerEnabled;
        RetentionDays = settings.ProductionRetentionDays.ToString(CultureInfo.InvariantCulture);

        var selectedKey = SelectedPathTemplate?.Key;
        PathTemplates.Clear();
        foreach (var entry in settings.PathTemplates)
            PathTemplates.Add(new FilePathEntryRowViewModel(entry));
        SelectedPathTemplate = PathTemplates.FirstOrDefault(r => string.Equals(r.Key, selectedKey, StringComparison.OrdinalIgnoreCase))
            ?? PathTemplates.FirstOrDefault();
        SaveCommand.NotifyCanExecuteChanged();
    }

    private DataStorageSettings Draft()
    {
        TryParseRetentionDays(RetentionDays, out var days);
        return new()
        {
            LocalPath = LocalPath,
            ServerPath = ServerPath,
            ServerEnabled = ServerEnabled,
            ProductionRetentionDays = days,
            PathTemplates = PathTemplates.Select(row => row.ToEntry()).ToArray()
        };
    }

    private static bool TryParseRetentionDays(string? text, out int days)
        => int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out days)
           && DataStorageSettingsStore.IsValidRetentionDays(days);

    private static string PathError(string path) => DataStorageSettingsStore.NormalizeDirectory(path) is null
        ? LangService.Instance.GetValue("DataStorageAbsoluteDirectoryRequired")
        : "";

    private static bool HasAccess() => PermissionSession.Current.CanAccess(ApplicationPermissions.DataStorage);
}
