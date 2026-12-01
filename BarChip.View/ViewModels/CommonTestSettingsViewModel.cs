using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using BarChip.Common.Models;
using BarChip.Language;
using BarChip.View.Store;
using Prism.Mvvm;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public sealed class CommonTestSettingsViewModel : BindableBase
{
    private readonly AppContext _context;

    public CommonTestSettingsViewModel(AppContext context)
    {
        _context = context;
        WeakEventManager<AppContext, ActiveModelChangedEventArgs>.AddHandler(
            context, nameof(context.ActiveModelChanged), OnActiveModelChanged);
        WeakEventManager<AppContext, EventArgs>.AddHandler(
            context, nameof(context.SavedChipsPerBarChanged), OnSavedChipsPerBarChanged);
        WeakEventManager<LangService, EventArgs>.AddHandler(
            LangService.Instance, nameof(LangService.LanguageChanged), OnLanguageChanged);
        BindPlan();
    }

    public CommonTestSettings? Parameters { get; private set => SetProperty(ref field, value); }

    public int ChipsPerBar
    {
        get => _context.Condition?.OperationCondition.SelectedMagazine.ChipsPerBar ?? 1;
        set
        {
            if (_context.Condition?.OperationCondition.SelectedMagazine is not { } magazine || magazine.ChipsPerBar == value)
                return;
            magazine.ChipsPerBar = value;
            RaisePropertyChanged();
            RaisePropertyChanged(Binding.IndexerName);
            _context.NotifyCommonTestSettingsChanged();
        }
    }

    public string this[string fieldName]
    {
        get
        {
            var key = fieldName == nameof(ChipsPerBar) && ChipsPerBar is < 1 or > 1000
                ? "UiChipsPerBarMustBeBetween1And1000"
                : Parameters?.GetValidationErrors().FirstOrDefault(error => error.Field == fieldName).MessageKey;
            return key is null ? "" : LangService.Instance.GetValue(key);
        }
    }

    private void BindPlan()
    {
        if (Parameters is { } previous)
            PropertyChangedEventManager.RemoveHandler(previous, OnParametersChanged, "");
        Parameters = _context.Condition?.CommonTestSettings;
        if (Parameters is { } current)
            PropertyChangedEventManager.AddHandler(current, OnParametersChanged, "");
        OnSavedChipsPerBarChanged(null, EventArgs.Empty);
    }

    private void OnActiveModelChanged(object? sender, ActiveModelChangedEventArgs args) => BindPlan();

    private void OnSavedChipsPerBarChanged(object? sender, EventArgs args)
    {
        RaisePropertyChanged(nameof(ChipsPerBar));
        RaisePropertyChanged(Binding.IndexerName);
    }

    private void OnParametersChanged(object? sender, PropertyChangedEventArgs args)
    {
        // 开关及电压下限会影响其他输入框的校验提示。
        RaisePropertyChanged(Binding.IndexerName);
        _context.NotifyCommonTestSettingsChanged();
    }

    private void OnLanguageChanged(object? sender, EventArgs args) => RaisePropertyChanged(Binding.IndexerName);
}
