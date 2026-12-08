using System.Windows;
using BarChip.Flow.Preflight;
using BarChip.Flow.Runtime;
using BarChip.Language;
using BarChip.PermissionControl;
using BarChip.Share.Services;
using BarChip.View.Services.Appearance;
using BarChip.View.Store;
using CommunityToolkit.Mvvm.Input;
using FlowEngine;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>以测试计划为配置来源，复用工位画布的全部编辑交互。</summary>
public sealed partial class ProductionPreflightViewModel : FlowConfigurationViewModel, IPlanConfigurationDraft
{
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private readonly INotificationService _notifications;

    public ProductionPreflightViewModel(AppContext context, FlowRuntimeServices services, ThemeService theme,
        INotificationService notifications)
        : base(context, services, theme, null, FlowActionScope.Preflight)
    {
        _notifications = notifications;
        context.RegisterModelDraft(this);
        WeakEventManager<AppContext, EventArgs>.AddHandler(
            context, nameof(context.PreflightConfigurationChanged), PreflightChanged);
        WeakEventManager<AppContext, ActiveModelChangedEventArgs>.AddHandler(
            context, nameof(context.ActiveModelChanged), ActiveModelChanged);
        WeakEventManager<PermissionSession, EventArgs>.AddHandler(
            PermissionSession.Current, nameof(PermissionSession.Changed), AccessChanged);
    }

    public bool HasUnsavedChanges => Context.HasUnsavedPreflight;

    private bool CanSave() => HasConfiguration && HasUnsavedChanges && PermissionSession.Current.CanAccess(PermissionCode);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        var language = LangService.Instance;
        try
        {
            await SavePendingAsync();
            _notifications.Success(language.GetValue("UiSavedSuccessfully"), waitTime: 2);
        }
        catch (Exception ex)
        {
            _notifications.Error(language.Format("UiSaveFailed0", language.TranslateMessage(ex.Message)));
        }
    }

    public async Task SavePendingAsync()
    {
        await _saveGate.WaitAsync();
        try
        {
            PermissionSession.Current.Demand(PermissionCode);
            if (Context.Condition is not { } owner || !HasUnsavedChanges) return;
            var revision = EditRevision;
            var snapshot = owner.PreflightFlow.Clone();
            var issues = await Task.Run(() => Services.Validator.Validate(snapshot, actionScope: FlowActionScope.Preflight)
                .Concat(ProductionPreflight.FindUnavailableActions(Services, snapshot)).ToArray());
            if (issues.Length > 0)
            {
                ReportValidationIssues(revision, issues);
                throw new InvalidOperationException(LangService.Instance.GetValue("UiPreflightSaveValidationFailed"));
            }

            // 校验和写入使用同一快照，校验期间发生的新修改仍保留为草稿。
            PermissionSession.Current.Demand(PermissionCode);
            await Context.SavePreflightAsync(owner, snapshot);
        }
        finally { _saveGate.Release(); }
    }

    // 只在计划切换成功后换图，切换失败时继续显示原计划的草稿。
    Task IModelDraft.ReloadForModelAsync() => Task.CompletedTask;

    private void ActiveModelChanged(object? sender, ActiveModelChangedEventArgs e)
    {
        LoadCurrentPreflight();
        RefreshSaveState();
    }

    private void PreflightChanged(object? sender, EventArgs e) => RefreshSaveState();
    private void AccessChanged(object? sender, EventArgs e) => SaveCommand.NotifyCanExecuteChanged();

    private void RefreshSaveState()
    {
        RaisePropertyChanged(nameof(HasUnsavedChanges));
        SaveCommand.NotifyCanExecuteChanged();
    }
}
