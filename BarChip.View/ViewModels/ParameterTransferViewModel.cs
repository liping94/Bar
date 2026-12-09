using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using BarChip.Language;
using BarChip.PermissionControl;
using BarChip.Share.Localization;
using BarChip.Share.Services;
using BarChip.View.Store;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace BarChip.View.ViewModels;

public sealed class ParameterTransferModuleViewModel(ParameterTransferModule module, int count, Action selectionChanged) : LocalizedBindableBase
{
    public string Id => module.Id;
    [LocalizedProperty] public string Name => LangService.Instance.GetValue(module.NameKey);
    [LocalizedProperty] public string Content => LangService.Instance.GetValue(module.ContentKey);
    public int FileCount => count;
    public bool IsAvailable => count > 0;
    public bool IsSelected
    {
        get;
        set { if (SetProperty(ref field, value)) selectionChanged(); }
    } = count > 0 && module.DefaultSelected;
}

/// <summary>页面只负责选择和交互，归档与启动提交交给迁移服务。</summary>
public sealed partial class ParameterTransferViewModel(ParameterTransferService transfer, INotificationService notifications) : LocalizedBindableBase
{
    private string? _source;
    private ParameterTransferPreview? _preview;
    private readonly ObservableCollection<ParameterTransferModuleViewModel> _exportModules = new();
    private readonly ObservableCollection<ParameterTransferModuleViewModel> _importModules = new();

    public ObservableCollection<ParameterTransferModuleViewModel> Modules => IsImportMode ? _importModules : _exportModules;
    public bool IsImportMode
    {
        get;
        set
        {
            if (!SetProperty(ref field, value)) return;
            RaisePropertyChanged(nameof(IsExportMode));
            RaisePropertyChanged(nameof(Modules));
            SelectionChanged();
        }
    }
    public bool IsExportMode => !IsImportMode;
    public bool IsBusy
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                RaisePropertyChanged(nameof(CanInteract));
                SelectionChanged();
            }
        }
    }
    public bool CanInteract => !IsBusy;
    public bool HasPendingImport { get; private set => SetProperty(ref field, value); }
    public string PackageName { get; private set => SetProperty(ref field, value); } = "";
    public string PackageCreatedAt { get; private set => SetProperty(ref field, value); } = "";
    public bool HasPackage => _preview is not null;
    [LocalizedProperty] public string SelectionSummary => LangService.Instance.Format("TransferSelection", Modules.Count(module => module.IsSelected),
        Modules.Where(module => module.IsSelected).Sum(module => module.FileCount));

    private bool CanOperate() => !IsBusy && HasAccess();
    private bool CanTransfer() => CanOperate() && Modules.Any(module => module.IsSelected && module.IsAvailable);
    private static bool HasAccess() => PermissionSession.Current.CanAccess(ApplicationPermissions.ParameterTransfer);

    [RelayCommand]
    private void SetExportMode() => IsImportMode = false;

    [RelayCommand(CanExecute = nameof(CanOperate))]
    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            var counts = await Task.Run(transfer.CountLocalFiles);
            Populate(_exportModules, counts);
            HasPendingImport = transfer.HasPendingImport;
        }
        catch (Exception ex) { ReportError(ex); }
        finally { IsBusy = false; }
    }

    [RelayCommand(CanExecute = nameof(CanOperate))]
    private async Task BrowsePackageAsync()
    {
        var dialog = new OpenFileDialog { Title = Text("TransferChoosePackage"), Filter = Text("TransferFileFilter"), CheckFileExists = true };
        if (dialog.ShowDialog(Application.Current.MainWindow) != true) return;
        IsBusy = true;
        try
        {
            // 新文件校验成功后才替换预览，读取失败保留原来的选择。
            var preview = await Task.Run(() => transfer.PreviewAsync(dialog.FileName));
            _source = dialog.FileName;
            _preview = preview;
            PackageName = Path.GetFileName(_source);
            PackageCreatedAt = preview.Manifest.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            Populate(_importModules, preview.Manifest.Files.GroupBy(file => file.Module).ToDictionary(group => group.Key, group => group.Count()));
            RaisePropertyChanged(nameof(HasPackage));
        }
        catch (Exception ex) { ReportError(ex); }
        finally { IsBusy = false; }
    }

    [RelayCommand(CanExecute = nameof(CanTransfer))]
    private async Task ExportAsync()
    {
        if (IsImportMode) return;
        var selected = SelectedModules();
        var dialog = new SaveFileDialog
        {
            Title = Text("TransferExport"), Filter = Text("TransferFileFilter"), DefaultExt = ".barparams",
            FileName = "BarChip-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".barparams", AddExtension = true
        };
        if (dialog.ShowDialog(Application.Current.MainWindow) != true) return;
        IsBusy = true;
        try
        {
            if (selected.Contains("database") && !await notifications.ConfirmAsync(Text("TransferDatabaseWarning"))) return;
            if (!HasAccess()) return;
            await Task.Run(() => transfer.ExportAsync(dialog.FileName, selected));
            notifications.Success(Text("TransferExported"));
        }
        catch (Exception ex) { ReportError(ex); }
        finally { IsBusy = false; }
    }

    [RelayCommand(CanExecute = nameof(CanTransfer))]
    private async Task ImportAsync()
    {
        if (!IsImportMode || _source is null || _preview is null) return;
        IsBusy = true;
        try
        {
            var selected = SelectedModules();
            var names = string.Join("、", Modules.Where(module => module.IsSelected).Select(module => module.Name));
            if (!await notifications.ConfirmAsync(LangService.Instance.Format("TransferConfirmImport", names))) return;
            if (selected.Contains("hardware") && !await notifications.ConfirmAsync(Text("TransferHardwareWarning"))) return;
            if (!HasAccess()) return;
            var expected = _preview.Manifest;
            await Task.Run(() => transfer.StageImportAsync(_source, selected, expected));
            HasPendingImport = true;
            notifications.Success(Text("TransferStaged"), waitTime: 8);
        }
        catch (Exception ex) { ReportError(ex); }
        finally { IsBusy = false; }
    }

    [RelayCommand(CanExecute = nameof(CanOperate))]
    private async Task CancelImportAsync()
    {
        IsBusy = true;
        try
        {
            if (!await notifications.ConfirmAsync(Text("TransferCancelConfirm")) || !HasAccess()) return;
            transfer.CancelPendingImport();
            HasPendingImport = false;
            notifications.Info(Text("TransferCancelled"));
        }
        catch (Exception ex) { ReportError(ex); }
        finally { IsBusy = false; }
    }

    [RelayCommand(CanExecute = nameof(CanOperate))]
    private void SelectAll()
    {
        foreach (var module in Modules.Where(module => module.IsAvailable)) module.IsSelected = true;
    }

    [RelayCommand(CanExecute = nameof(CanOperate))]
    private void ClearSelection()
    {
        foreach (var module in Modules) module.IsSelected = false;
    }

    private string[] SelectedModules() => Modules.Where(module => module.IsSelected && module.IsAvailable).Select(module => module.Id).ToArray();

    private void Populate(ObservableCollection<ParameterTransferModuleViewModel> items, IReadOnlyDictionary<string, int> counts)
    {
        var previous = items.ToDictionary(item => item.Id, item => item.IsSelected);
        items.Clear();
        foreach (var module in ParameterTransferService.Modules)
        {
            var item = new ParameterTransferModuleViewModel(module, counts.GetValueOrDefault(module.Id), SelectionChanged);
            if (previous.TryGetValue(module.Id, out var selected)) item.IsSelected = selected && item.IsAvailable;
            items.Add(item);
        }
        SelectionChanged();
    }

    private void SelectionChanged()
    {
        RaisePropertyChanged(nameof(SelectionSummary));
        LoadCommand.NotifyCanExecuteChanged();
        BrowsePackageCommand.NotifyCanExecuteChanged();
        ExportCommand.NotifyCanExecuteChanged();
        ImportCommand.NotifyCanExecuteChanged();
        CancelImportCommand.NotifyCanExecuteChanged();
        SelectAllCommand.NotifyCanExecuteChanged();
        ClearSelectionCommand.NotifyCanExecuteChanged();
    }

    private void ReportError(Exception ex)
    {
        Serilog.Log.Error(ex, "参数迁移失败");
        var key = ex.Message is "TransferInvalidPackage" or "TransferDestinationInvalid" or "TransferPackageChanged" ? ex.Message : "TransferFailed";
        notifications.Error(Text(key));
    }

    private static string Text(string key) => LangService.Instance.GetValue(key);
}
