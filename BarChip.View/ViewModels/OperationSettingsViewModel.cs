using BarChip.View.Conditions;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public partial class OperationSettingsViewModel : BindableBase, IDialogResultable<bool>
{
   private readonly Func<OperationSettingsViewModel, Task> _save;
   public OperationSettingsViewModel(OperationCondition source, bool readOnly, Func<OperationSettingsViewModel, Task> save)
   {
      Columns = source.MagazineColumns.ToString(); Rows = source.SlotsPerColumn.ToString(); Chips = source.ChipsPerBar.ToString();
      IsReadOnly = readOnly; _save = save;
   }
   public string Columns { get; set => SetProperty(ref field, value); }
   public string Rows { get; set => SetProperty(ref field, value); }
   public string Chips { get; set => SetProperty(ref field, value); }
   public int ColumnsValue => int.Parse(Columns);
   public int RowsValue => int.Parse(Rows);
   public int ChipsValue => int.Parse(Chips);
   public bool IsReadOnly { get; }
   public bool CanEdit => !IsReadOnly && !IsSaving;
   public bool IsSaving { get; private set => SetProperty(ref field, value); }
   public string ErrorMessage { get; private set => SetProperty(ref field, value); } = "";
   public bool Result { get; set; }
   public Action? CloseAction { get; set; }
   private bool CanClose() => !IsSaving;
   [RelayCommand(CanExecute = nameof(CanClose))]
   private void Close() { Result = false; CloseAction?.Invoke(); }
   [RelayCommand(CanExecute = nameof(CanEdit))]
   private async Task SaveAsync()
   {
      if (!CanEdit) return;
      if (!int.TryParse(Columns, out var columns) || columns is < 1 or > 8
          || !int.TryParse(Rows, out var rows) || rows is < 1 or > 100
          || !int.TryParse(Chips, out var chips) || chips is < 1 or > 1000)
      { ErrorMessage = "列数为 1–8，每列孔数为 1–100，Chip 数为 1–1000。"; return; }
      IsSaving = true; ErrorMessage = ""; RefreshCommands();
      try { await _save(this); Result = true; CloseAction?.Invoke(); }
      catch (Exception ex) { ErrorMessage = ex.GetBaseException().Message; }
      finally { IsSaving = false; RefreshCommands(); }
   }
   private void RefreshCommands()
   {
      RaisePropertyChanged(nameof(CanEdit)); SaveCommand.NotifyCanExecuteChanged(); CloseCommand.NotifyCanExecuteChanged();
   }
}
