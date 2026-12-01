using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using BarChip.Common.Models;
using BarChip.Language;
using BarChip.PermissionControl;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;
using Prism.Mvvm;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public sealed partial class MachineTestSettingsViewModel : BindableBase
{
    private readonly AppContext _context;
    private bool _hasChanges;

    public MachineTestSettingsViewModel(AppContext context)
    {
        _context = context;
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
            Growl.Error(Notification(LangService.Instance.Format("UiLoadFailed0", ex.Message)));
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
            Growl.Success(Notification(LangService.Instance.GetValue("UiSavedSuccessfully")));
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "保存机台测试设置失败");
            Growl.Error(Notification(LangService.Instance.GetValue("TcSaveFailed")));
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

    private static GrowlInfo Notification(string message) => new()
    {
        Message = message,
        Token = "HomePage",
        ShowDateTime = false
    };
}
