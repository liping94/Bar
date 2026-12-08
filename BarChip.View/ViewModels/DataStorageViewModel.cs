using System.Windows;
using System.Windows.Interop;
using BarChip.Common.Models;
using BarChip.Language;
using BarChip.PermissionControl;
using BarChip.Share.Localization;
using BarChip.Share.Services;
using BarChip.View.Store;
using CommunityToolkit.Mvvm.Input;
using AppContext = BarChip.View.Store.AppContext;
using Forms = System.Windows.Forms;

namespace BarChip.View.ViewModels;

public sealed partial class DataStorageViewModel(AppContext context, INotificationService notifications) : LocalizedBindableBase
{
    private DataStorageSettings? _saved;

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

    [LocalizedProperty]
    public string LocalPathError => _saved is null ? "" : PathError(LocalPath);

    [LocalizedProperty]
    public string ServerPathError => ServerEnabled ? PathError(ServerPath) : "";

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (_saved is not null || !HasAccess()) return;

        LoadFailed = false;
        try
        {
            Apply(await context.DataStorage.ReadAsync());
            CanEdit = true;
        }
        catch (Exception ex)
        {
            LoadFailed = true;
            Serilog.Log.Error(ex, "读取数据存储配置失败");
            notifications.Error(LangService.Instance.Format("UiLoadFailed0", ex.Message));
        }
    }

    private bool CanSave() => CanEdit && Draft() != _saved && LocalPathError.Length == 0 && ServerPathError.Length == 0;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (!CanSave() || !HasAccess()) return;

        CanEdit = false;
        try
        {
            Apply(await context.DataStorage.SaveAsync(Draft()));
            notifications.Success(LangService.Instance.GetValue("UiSavedSuccessfully"));
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "保存数据存储配置失败");
            notifications.Error(LangService.Instance.GetValue("TcSaveFailed"));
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
            notifications.Error(LangService.Instance.GetValue("DataStorageBrowseFailed"));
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
    }

    private DataStorageSettings Draft() => new()
    {
        LocalPath = LocalPath,
        ServerPath = ServerPath,
        ServerEnabled = ServerEnabled
    };

    private static string PathError(string path) => DataStorageSettingsStore.NormalizeDirectory(path) is null
        ? LangService.Instance.GetValue("DataStorageAbsoluteDirectoryRequired")
        : "";

    private static bool HasAccess() => PermissionSession.Current.CanAccess(ApplicationPermissions.DataStorage);
}
