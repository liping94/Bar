using BarChip.View.Conditions;
using BarChip.View.Uc.UcMatrix;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public partial class OperationSettingsViewModel : BindableBase, IDialogResultable<bool>
{
   private readonly Func<OperationSettingsViewModel, Task> _save;
   private int _lastCapacity = 34;
   public OperationSettingsViewModel(OperationCondition source, bool readOnly, Func<OperationSettingsViewModel, Task> save, bool isNew = false)
   {
      var type = source.MagazineTypes.FirstOrDefault(t => t.Id == source.SelectedMagazineTypeId)
         ?? new() { Rows = source.SlotsPerColumn, Columns = source.MagazineColumns, SlotCount = source.SlotsPerColumn * source.MagazineColumns };
      Id = isNew ? Guid.NewGuid() : type.Id; IsNew = isNew;
      Name = type.Name; Columns = type.Columns.ToString(); Rows = type.Rows.ToString(); Total = type.SlotCount.ToString();
      Direction = type.Direction; StartCorner = type.StartCorner; Chips = source.ChipsPerBar.ToString();
      IsReadOnly = readOnly; _save = save;
   }
   public Guid Id { get; }
   public bool IsNew { get; }
   public string Title => IsNew ? "新增料盒类型" : "料盒设置";
   public string Name { get; set => SetProperty(ref field, value); }
   public string Columns { get; set { if (SetProperty(ref field, value)) UpdateCapacity(); } } = "2";
   public string Rows { get; set { if (SetProperty(ref field, value)) UpdateCapacity(); } } = "17";
   public string Total { get; set => SetProperty(ref field, value); } = "34";
   public string Chips { get; set => SetProperty(ref field, value); }
   public MatrixArrangeDirection Direction { get; set => SetProperty(ref field, value); }
   public MatrixStartCorner StartCorner { get; set => SetProperty(ref field, value); }
   public IReadOnlyList<MagazineDirectionItem> Directions { get; } = new[]
   { new MagazineDirectionItem(MatrixArrangeDirection.RowFirst, "横向"), new MagazineDirectionItem(MatrixArrangeDirection.ColumnFirst, "纵向") };
   public IReadOnlyList<MagazineCornerItem> Corners { get; } = new[]
   { new MagazineCornerItem(MatrixStartCorner.TopLeft, "左上 ↖"), new MagazineCornerItem(MatrixStartCorner.TopRight, "右上 ↗"),
     new MagazineCornerItem(MatrixStartCorner.BottomLeft, "左下 ↙"), new MagazineCornerItem(MatrixStartCorner.BottomRight, "右下 ↘") };
   public int Capacity => int.TryParse(Rows, out var rows) && rows is >= 1 and <= 100
      && int.TryParse(Columns, out var columns) && columns is >= 1 and <= 100 ? rows * columns : 0;
   private void UpdateCapacity()
   {
      if (Capacity > 0)
      {
         if (int.TryParse(Total, out var total) && total == _lastCapacity) Total = Capacity.ToString();
         _lastCapacity = Capacity;
      }
      RaisePropertyChanged(nameof(Capacity));
   }
   public int ColumnsValue => int.Parse(Columns);
   public int RowsValue => int.Parse(Rows);
   public int ChipsValue => int.Parse(Chips);
   public int TotalValue => int.Parse(Total);
   public MagazineTypeCondition CreateType() => new() { Id = Id, Name = Name.Trim(), Rows = RowsValue, Columns = ColumnsValue,
      SlotCount = TotalValue, Direction = Direction, StartCorner = StartCorner };
   public bool IsReadOnly { get; internal set { if (SetProperty(ref field, value)) RefreshCommands(); } }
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
      if (!int.TryParse(Columns, out _) || !int.TryParse(Rows, out _) || !int.TryParse(Total, out _))
      { ErrorMessage = "行数、列数和总孔位须为整数。"; return; }
      if (!int.TryParse(Chips, out var chips) || chips is < 1 or > 1000)
      { ErrorMessage = "每根 Bar 的 Chip 数应为 1–1000。"; return; }
      try { CreateType().Validate(); }
      catch (Exception ex) { ErrorMessage = ex.Message; return; }
      IsSaving = true; Result = false; ErrorMessage = ""; RefreshCommands();
      try { await _save(this); Result = true; }
      catch (Exception ex) { ErrorMessage = ex.GetBaseException().Message; }
      finally { IsSaving = false; RefreshCommands(); }
      if (Result) CloseAction?.Invoke();
   }
   private void RefreshCommands()
   {
      RaisePropertyChanged(nameof(CanEdit)); SaveCommand.NotifyCanExecuteChanged(); CloseCommand.NotifyCanExecuteChanged();
   }
}

public sealed record MagazineDirectionItem(MatrixArrangeDirection Value, string Name);
public sealed record MagazineCornerItem(MatrixStartCorner Value, string Name);
