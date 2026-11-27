using BarChip.PermissionControl;
using BarChip.View.Services.Plots;
using BarChip.View.ViewModels.Plots;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;

namespace BarChip.View.ViewModels;

public partial class CurvilinearViewModel
{
    // 统一保存与删除的顺序，避免统一保存把刚删除的新草稿再次写回。
    private readonly SemaphoreSlim _typeChangesGate = new(1, 1);
    private TypeDeletionRequest? _pendingTypeDeletion;

    /// <summary>固定确认时的工位、型号、编辑器和保存版本，避免切换后删除其他配置。</summary>
    private sealed record TypeDeletionRequest(Guid StationId, object? ModelScope,
        PlotTypeConfigurationService Store, PlotTypeEditorViewModel Type, long? Revision);

    private bool CanDeleteType() => HasType() && _pendingTypeDeletion is null;

    /// <summary>在主窗口的统一提示宿主中确认删除当前曲线类型。</summary>
    [RelayCommand(CanExecute = nameof(CanDeleteType))]
    private void DeleteType()
    {
        if (!CanDeleteType()) return;
        var type = SelectedType!;
        var request = new TypeDeletionRequest(Station!.Id, _context.Condition, Store, type, type.Saved?.Revision);
        _pendingTypeDeletion = request;
        DeleteTypeCommand.NotifyCanExecuteChanged();
        Growl.Ask(new GrowlInfo
        {
            Message = Language.LangService.Instance.Format("UiConfirmDeleteChartType", Station.Info?.Description, type.Name),
            ConfirmStr = Language.LangService.Instance.GetValue("CsvTemplateDelete"),
            CancelStr = Language.LangService.Instance.GetValue("DbCancel"),
            Token = "HomePage",
            ActionBeforeClose = confirmed =>
            {
                if (!ReferenceEquals(_pendingTypeDeletion, request)) return true;
                _pendingTypeDeletion = null;
                DeleteTypeCommand.NotifyCanExecuteChanged();
                if (confirmed) _ = DeleteTypeConfirmedAsync(request);
                // 只关闭这条确认，不清空 HomePage 上其他通知。
                return true;
            }
        });
    }

    /// <summary>废弃离开页面或工位后仍在等待用户响应的删除请求。</summary>
    private void CancelTypeDeletion()
    {
        _pendingTypeDeletion = null;
        DeleteTypeCommand.NotifyCanExecuteChanged();
    }

    /// <summary>保存删除结果，成功后再移除编辑器和工位草稿。</summary>
    private async Task DeleteTypeConfirmedAsync(TypeDeletionRequest request)
    {
        await _typeChangesGate.WaitAsync();
        var enteredBusy = false;
        try
        {
            if (!CanEdit || Station?.Id != request.StationId || !ReferenceEquals(Store, request.Store)
                || !ReferenceEquals(_context.Condition, request.ModelScope) || !Types.Contains(request.Type)) return;
            PermissionSession.Current.Demand("Test.Parameters.Curves");
            if (request.Type.Saved?.Revision != request.Revision
                || (request.Revision is null && request.Store.Find(request.Type.ConfigId) is not null))
                throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiThisTypeWasModifiedReloadSavedSettingsBeforeEditing"));

            enteredBusy = true;
            IsBusy = true;
            if (request.Revision is { } revision)
                await request.Store.DeleteAsync(request.Type.ConfigId, revision);

            // 型号可能在异步写入期间切换；持久化完成后不再修改新型号的页面缓存。
            if (ReferenceEquals(_context.Condition, request.ModelScope)) RemoveDeletedType(request);
            Growl.Success(new GrowlInfo
            {
                Message = Language.LangService.Instance.Format("UiChartTypeDeleted", request.Type.Name),
                Token = "HomePage", ShowDateTime = false, WaitTime = 3
            });
        }
        catch (Exception ex)
        {
            Growl.Error(new GrowlInfo
            {
                Message = Language.LangService.Instance.Format("UiDeleteFailed0", ex.GetBaseException().Message),
                Token = "HomePage", ShowCloseButton = true
            });
        }
        finally
        {
            if (enteredBusy) IsBusy = false;
            _typeChangesGate.Release();
        }
    }

    /// <summary>同步当前列表和离开工位时缓存的选择，避免被删除类型从草稿中恢复。</summary>
    private void RemoveDeletedType(TypeDeletionRequest request)
    {
        request.Type.EditedEvent -= OnEdited;
        if (ReferenceEquals(Store, request.Store) && Station?.Id == request.StationId)
        {
            var wasSelected = ReferenceEquals(SelectedType, request.Type);
            Types.Remove(request.Type);
            TypeView.Refresh();
            if (wasSelected || SelectedType is null) SelectedType = TypeView.Cast<PlotTypeEditorViewModel>().FirstOrDefault();
            ErrorMessage = "";
            RefreshActionChoices(); UpdatePreview(); RefreshCommands(); CacheDraft();
        }
        else if (_stationDrafts.TryGetValue(request.StationId, out var draft))
        {
            var remaining = draft.Types.Where(type => type.ConfigId != request.Type.ConfigId).ToArray();
            var selectionRemoved = draft.Selected?.ConfigId == request.Type.ConfigId;
            var selected = selectionRemoved ? remaining.FirstOrDefault() : draft.Selected;
            _stationDrafts[request.StationId] = draft with
            {
                Types = remaining, Selected = selected,
                Axis = selectionRemoved ? selected?.Axes.FirstOrDefault() : draft.Axis,
                Series = selectionRemoved ? selected?.Series.FirstOrDefault() : draft.Series
            };
        }
    }
}
