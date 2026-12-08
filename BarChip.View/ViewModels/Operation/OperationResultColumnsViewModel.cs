using BarChip.Language;
using BarChip.Share.Localization;
using BarChip.Share.Services;
using BarChip.View.Models.Operation;
using BarChip.View.Services.Operation;
using BarChip.View.Uc;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;

namespace BarChip.View.ViewModels.Operation;

public sealed partial class OperationResultColumnsViewModel : LocalizedBindableBase, IDialogResultable<bool>
{
   private readonly Dictionary<Guid, ScopeDraft> _scopes = new();
   private readonly Func<OperationResultLayout?, OperationResultPalette, Task> _save;
   private readonly INotificationService _notifications;
   private OperationResultScopeOption _selectedScope;
   private ScopeDraft CurrentScope => _scopes[_selectedScope.StationId ?? Guid.Empty];
   private OperationResultColorDraft? _editingColor;

   internal OperationResultColumnsViewModel(IReadOnlyList<OperationResultScopeOption> stations,
      IReadOnlyDictionary<Guid, IReadOnlyList<OperationResultColumn>> stationFields, Guid? initialStation,
      OperationResultLayout? layout, OperationResultPalette palette, Func<OperationResultLayout?, OperationResultPalette, Task> save,
      INotificationService? notifications = null)
   {
      _save = save;
      _notifications = notifications ?? GrowlNotificationService.Default;
      var commonFields = OperationResultFieldCatalogue.CommonFields;
      var commonKeys = commonFields.Select(field => field.Key).ToHashSet(StringComparer.Ordinal);
      _scopes.Add(Guid.Empty, new(commonFields,
         layout?.CommonColumns?.Where(column => commonKeys.Contains(column.Key)) ?? OperationResultFieldCatalogue.DefaultCommon));
      foreach (var station in stations)
         if (station.StationId is { } id)
            _scopes.Add(id, new(stationFields.GetValueOrDefault(id) ?? [], layout?.StationColumns?.GetValueOrDefault(id) ?? []));

      // 弹窗使用独立的选中状态。切换编辑范围时，底表仍显示打开弹窗前的工位。
      Scopes =
      [
         new(null, "UiOperationResultCommonColumns", SelectScope, resourceName: true),
         .. stations.Select(station => station.ForSelection(SelectScope))
      ];
      _selectedScope = Scopes.FirstOrDefault(scope => scope.StationId == initialStation) ?? Scopes[0];
      _selectedScope.SetSelected(true);
      Colors =
      [
         new(palette.PassColor, "SuccessBrush", "UiOperationResultPass"),
         new(palette.FailColor, "DangerBrush", "UiOperationResultFail"),
         new(palette.NeutralColor, "TextMutedBrush", "UiNotEvaluated")
      ];
      foreach (var color in Colors)
         color.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(OperationResultColorDraft.Text)) SaveCommand.NotifyCanExecuteChanged(); };
      LoadScope();
   }

   public IReadOnlyList<OperationResultScopeOption> Scopes { get; }
   public ObservableCollection<OperationResultColumnDraft> Columns => CurrentScope.Columns;
   public IReadOnlyList<OperationResultFieldOption> AvailableFields { get; private set => SetProperty(ref field, value); } = [];
   public bool HasNoAvailableFields => AvailableFields.Count == 0;
   public OperationResultFieldOption? AvailableField
   {
      get;
      set { if (SetProperty(ref field, value)) AddColumnCommand.NotifyCanExecuteChanged(); }
   }
   public OperationResultColumnDraft? SelectedColumn
   {
      get;
      set
      {
         if (!SetProperty(ref field, value)) return;
         if (value is not null && Columns.Contains(value)) CurrentScope.Selection = value;
         RaisePropertyChanged(nameof(HasSelectedColumn));
         RefreshSelection();
      }
   }

   public IReadOnlyList<OperationResultColorDraft> Colors { get; }
   public bool IsSaving
   {
      get;
      private set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(IsInteractive)); }
   }
   public bool IsInteractive => !IsSaving;
   public bool HasSelectedColumn => SelectedColumn is not null;
   public bool IsColorPickerOpen { get; set => SetProperty(ref field, value); }
   public SolidColorBrush? ColorDraft { get; set => SetProperty(ref field, value); }
   public bool Result { get; set; }
   public Action? CloseAction { get; set; }

   private void SelectScope(OperationResultScopeOption scope)
   {
      _selectedScope.SetSelected(false);
      _selectedScope = scope;
      scope.SetSelected(true);
      IsColorPickerOpen = false;
      LoadScope();
   }

   private void LoadScope()
   {
      RaisePropertyChanged(nameof(Columns));
      SelectedColumn = CurrentScope.Selection;
      RefreshAvailable();
   }

   private void RefreshAvailable()
   {
      var used = Columns.Select(column => column.Key).ToHashSet(StringComparer.Ordinal);
      AvailableField = null;
      AvailableFields = CurrentScope.Fields.Where(option => !used.Contains(option.Field.Key)).ToArray();
      RaisePropertyChanged(nameof(HasNoAvailableFields));
      RefreshSelection();
   }

   private void RefreshSelection()
   {
      MoveUpCommand.NotifyCanExecuteChanged();
      MoveDownCommand.NotifyCanExecuteChanged();
      RemoveColumnCommand.NotifyCanExecuteChanged();
   }

   private bool CanAddColumn() => AvailableField is not null && AvailableFields.Contains(AvailableField);

   [RelayCommand(CanExecute = nameof(CanAddColumn))]
   private void AddColumn()
   {
      if (!CanAddColumn() || AvailableField is not { } option) return;
      var column = new OperationResultColumnDraft(OperationResultFieldCatalogue.DefaultSetting(option.Field), option);
      Columns.Add(column);
      SelectedColumn = column;
      RefreshAvailable();
   }

   private int SelectedIndex => SelectedColumn is { } column ? Columns.IndexOf(column) : -1;
   private bool HasSelection() => SelectedIndex >= 0;
   private bool CanMoveUp() => SelectedIndex > 0;
   private bool CanMoveDown() => SelectedIndex >= 0 && SelectedIndex < Columns.Count - 1;

   [RelayCommand(CanExecute = nameof(CanMoveUp))] private void MoveUp() => MoveColumn(-1);
   [RelayCommand(CanExecute = nameof(CanMoveDown))] private void MoveDown() => MoveColumn(1);

   private void MoveColumn(int offset)
   {
      var index = SelectedIndex;
      var target = index + offset;
      if (index < 0 || target < 0 || target >= Columns.Count) return;
      var column = SelectedColumn;
      Columns.Move(index, target);
      SelectedColumn = column;
      RefreshSelection();
   }

   [RelayCommand(CanExecute = nameof(HasSelection))]
   private void RemoveColumn()
   {
      var index = SelectedIndex;
      if (index < 0) return;
      Columns.RemoveAt(index);
      SelectedColumn = Columns.Count == 0 ? null : Columns[Math.Min(index, Columns.Count - 1)];
      CurrentScope.Selection = SelectedColumn;
      RefreshAvailable();
   }

   [RelayCommand]
   private void Reset()
   {
      CurrentScope.Load(_selectedScope.StationId is null ? OperationResultFieldCatalogue.DefaultCommon : []);
      LoadScope();
   }

   [RelayCommand]
   private void ResetPalette()
   {
      IsColorPickerOpen = false;
      foreach (var color in Colors) color.Text = "";
   }

   private bool CanSave() => Colors.All(color => color.IsValid);

   [RelayCommand(CanExecute = nameof(CanSave))]
   private async Task SaveAsync()
   {
      if (IsSaving || !CanSave()) return;
      IsSaving = true;
      try
      {
         var common = _scopes[Guid.Empty].ToSettings();
         var stations = _scopes.Where(pair => pair.Key != Guid.Empty && pair.Value.Columns.Count > 0)
            .ToDictionary(pair => pair.Key, pair => pair.Value.ToSettings());
         var layout = new OperationResultLayout(common.SequenceEqual(OperationResultFieldCatalogue.DefaultCommon) ? null : common,
            stations.Count == 0 ? null : stations);
         await _save(layout.CommonColumns is null && layout.StationColumns is null ? null : layout,
            new(Colors[0].Code, Colors[1].Code, Colors[2].Code));
         Result = true;
         CloseAction?.Invoke();
      }
      catch (Exception error)
      {
         _notifications.Error(LangService.Instance.Format("UiSaveFailed0", LangService.Instance.TranslateMessage(error.Message)));
      }
      finally { IsSaving = false; }
   }

   [RelayCommand]
   private void Close()
   {
      if (IsSaving) return;
      if (IsColorPickerOpen) { IsColorPickerOpen = false; return; }
      CloseAction?.Invoke();
   }

   [RelayCommand]
   private void PickColor(OperationResultColorDraft color)
   {
      _editingColor = color;
      ColorDraft = color.Brush ?? Application.Current?.TryFindResource(color.ThemeBrush) as SolidColorBrush ?? Brushes.White;
      IsColorPickerOpen = true;
   }

   [RelayCommand]
   private void ConfirmColor()
   {
      if (_editingColor is { } color && ColorDraft is { } brush)
         color.Text = $"#{brush.Color.R:X2}{brush.Color.G:X2}{brush.Color.B:X2}";
      IsColorPickerOpen = false;
   }

   [RelayCommand] private void CancelColor() => IsColorPickerOpen = false;

   // 每个范围持有自己的草稿，切换工位时保留尚未保存的操作。
   private sealed class ScopeDraft
   {
      private readonly Dictionary<string, OperationResultFieldOption> _fields;

      public ScopeDraft(IEnumerable<OperationResultColumn> fields, IEnumerable<OperationResultColumnSetting> settings)
      {
         Fields = fields.Select(field => new OperationResultFieldOption(field)).ToArray();
         _fields = Fields.ToDictionary(option => option.Field.Key, StringComparer.Ordinal);
         Load(settings);
      }

      public IReadOnlyList<OperationResultFieldOption> Fields { get; }
      public ObservableCollection<OperationResultColumnDraft> Columns { get; } = [];
      public OperationResultColumnDraft? Selection { get; set; }

      public void Load(IEnumerable<OperationResultColumnSetting> settings)
      {
         Columns.Clear();
         foreach (var setting in settings) Columns.Add(new(setting, _fields.GetValueOrDefault(setting.Key)));
         Selection = Columns.FirstOrDefault();
      }

      public OperationResultColumnSetting[] ToSettings() => Columns.Select(column => column.ToSetting()).ToArray();
   }
}

public sealed class OperationResultFieldOption(OperationResultColumn field) : LocalizedBindableBase
{
   public OperationResultColumn Field { get; } = field;
   [LocalizedProperty] public string Label => Field.Header;
}

public sealed class OperationResultRuleOption(bool useQualification, string resourceKey) : LocalizedBindableBase
{
   public bool UseQualification { get; } = useQualification;
   [LocalizedProperty] public string Label => LangService.Instance.GetValue(resourceKey);
}

public sealed class OperationResultColumnDraft : LocalizedBindableBase
{
   private readonly OperationResultColumnSetting _original;
   private static readonly IReadOnlyList<OperationResultRuleOption> RuleOptions =
   [new(false, "UiOperationResultRuleNone"), new(true, "UiOperationResultRuleQualification")];

   internal OperationResultColumnDraft(OperationResultColumnSetting setting, OperationResultFieldOption? option)
   {
      _original = setting;
      Key = setting.Key;
      Field = option;
      IsVisible = setting.IsVisible;
      Alias = setting.Alias ?? "";
      UseQualification = setting.UseQualification && CanSetRule;
   }

   public string Key { get; }
   public OperationResultFieldOption? Field { get; }
   public bool IsAvailable => Field is not null;
   public bool IsVisible { get; set => SetProperty(ref field, value); }
   public string Alias { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(Label)); } }
   [LocalizedProperty] public string Source => Field?.Label ?? LangService.Instance.Format("UiOperationResultUnavailableField", Alias.Length > 0 ? Alias : Key);
   [LocalizedProperty] public string? DefaultHeader => Field?.Field.Header;
   [LocalizedProperty] public string Label => IsAvailable && !string.IsNullOrWhiteSpace(Alias) ? Alias.Trim() : Source;
   public IReadOnlyList<OperationResultRuleOption> Rules => RuleOptions;
   public bool CanSetRule => Field?.Field.GradeTarget is not null;
   public bool UseQualification { get; set => SetProperty(ref field, value); }

   internal OperationResultColumnSetting ToSetting() => IsAvailable
      ? new(Key, IsVisible, string.IsNullOrWhiteSpace(Alias) ? null : Alias.Trim(), CanSetRule && UseQualification)
      : _original;
}

public sealed class OperationResultColorDraft(string? text, string themeBrush, string labelKey) : LocalizedBindableBase
{
   public string ThemeBrush { get; } = themeBrush;
   public string Text
   {
      get;
      set
      {
         if (!SetProperty(ref field, value)) return;
         RaisePropertyChanged(nameof(Brush));
         RaisePropertyChanged(nameof(Error));
      }
   } = text ?? "";
   [LocalizedProperty] public string Label => LangService.Instance.GetValue(labelKey);
   [LocalizedProperty] public string? Error => IsValid ? null : LangService.Instance.GetValue("UiColorMustUseRRGGBBFormat");
   public SolidColorBrush? Brush => OperationResultColumns.ColorBrush(Code);
   internal bool IsValid => OperationResultPalette.ValidColor(Text.Trim());
   internal string? Code => OperationResultPalette.NormalizeColor(Text);
}
