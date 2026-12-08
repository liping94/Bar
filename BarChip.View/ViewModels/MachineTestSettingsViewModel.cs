using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using BarChip.Common.Models;
using BarChip.Language;
using BarChip.PermissionControl;
using BarChip.Share.Services;
using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public sealed partial class MachineTestSettingsViewModel : BindableBase
{
    private readonly AppContext _context;
    private readonly INotificationService _notifications;
    private bool _hasChanges;

    public MachineTestSettingsViewModel(AppContext context, INotificationService notifications)
    {
        _context = context;
        _notifications = notifications;
        WeakEventManager<LangService, EventArgs>.AddHandler(
            LangService.Instance, nameof(LangService.LanguageChanged), OnLanguageChanged);
    }

    public MachineTestSettings? Parameters { get; private set => SetProperty(ref field, value); }
    public bool CanEdit { get; private set => SetProperty(ref field, value); }
    public bool LoadFailed { get; private set => SetProperty(ref field, value); }

    public string this[string fieldName] => Parameters?.GetInvalidNumericFields().Contains(fieldName) == true
        ? LangService.Instance.GetValue("MachineTestPositiveInteger")
        : "";

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (Parameters is not null || !HasAccess()) return;

        LoadFailed = false;
        try
        {
            // 页面只编辑独立草稿，运行时从磁盘读取已保存的设置。
            Parameters = await _context.MachineTestSettingsStore.ReadAsync();
            Parameters.PropertyChanged += OnParametersChanged;
            CanEdit = true;
        }
        catch (Exception ex)
        {
            LoadFailed = true;
            Serilog.Log.Error(ex, "读取机台测试设置失败");
            _notifications.Error(LangService.Instance.Format("UiLoadFailed0", ex.Message));
        }
    }

    private bool CanSave() => CanEdit && _hasChanges && Parameters?.IsValid() == true;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (!CanSave() || !HasAccess() || Parameters is not { } parameters) return;

        CanEdit = false;
        try
        {
            await _context.MachineTestSettingsStore.SaveAsync(parameters);
            _hasChanges = false;
            _notifications.Success(LangService.Instance.GetValue("UiSavedSuccessfully"));
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "保存机台测试设置失败");
            _notifications.Error(LangService.Instance.GetValue("TcSaveFailed"));
        }
        finally
        {
            CanEdit = true;
            SaveCommand.NotifyCanExecuteChanged();
        }
    }

    private void OnParametersChanged(object? sender, PropertyChangedEventArgs e)
    {
        _hasChanges = true;
        RaisePropertyChanged(Binding.IndexerName);
        SaveCommand.NotifyCanExecuteChanged();
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => RaisePropertyChanged(Binding.IndexerName);

    private static bool HasAccess() => PermissionSession.Current.CanAccess(ApplicationPermissions.TestSettings);
}
