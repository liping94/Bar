using BarChip.View.Conditions;
using BarChip.View.Uc.UcMatrix;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public partial class OperationSettingsViewModel : BarChip.Share.Localization.LocalizedBindableBase, IDialogResultable<bool>
{
   private readonly Func<OperationSettingsViewModel, Task> _save;
   private int _lastCapacity = 34;
   /// <summary>
   /// 初始化 OperationSettingsViewModel 实例。
   /// </summary>
   /// <param name="source">数据来源。</param>
   /// <param name="readOnly">是否禁止编辑。</param>
   /// <param name="save">保存编辑内容的回调。</param>
   /// <param name="isNew">是否为新建条目。</param>
   public OperationSettingsViewModel(OperationCondition source, bool readOnly, Func<OperationSettingsViewModel, Task> save, bool isNew = false)
   {
      var type = source.MagazineTypes.FirstOrDefault(t => t.Id == source.SelectedMagazineTypeId)
         ?? new() { Rows = source.SlotsPerColumn, Columns = source.MagazineColumns, SlotCount = source.SlotsPerColumn * source.MagazineColumns };
      Id = isNew ? Guid.NewGuid() : type.Id; IsNew = isNew;
      Name = type.Name; Columns = type.Columns.ToString(); Rows = type.Rows.ToString(); Total = type.SlotCount.ToString();
      Direction = type.Direction; StartCorner = type.StartCorner; Chips = source.ChipsPerBar.ToString();
      IsReadOnly = readOnly; _save = save;
   }
   /// <summary>
   /// 稳定标识。
   /// </summary>
   public Guid Id { get; }
   /// <summary>
   /// 是否为新建条目。
   /// </summary>
   public bool IsNew { get; }
   /// <summary>
   /// 标题。
   /// </summary>
   [BarChip.Language.LocalizedProperty] public string Title => IsNew ? BarChip.Language.LangService.Instance.GetValue("UiAddMagazineType") : BarChip.Language.LangService.Instance.GetValue("UiMagazineSettings");
   /// <summary>
   /// 名称。
   /// </summary>
   public string Name { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 列集合。
   /// </summary>
   public string Columns { get; set { if (SetProperty(ref field, value)) UpdateCapacity(); } } = "2";
   /// <summary>
   /// 行集合。
   /// </summary>
   public string Rows { get; set { if (SetProperty(ref field, value)) UpdateCapacity(); } } = "17";
   /// <summary>
   /// 总数量。
   /// </summary>
   public string Total { get; set => SetProperty(ref field, value); } = "34";
   /// <summary>
   /// 芯片记录集合。
   /// </summary>
   public string Chips { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 坐标轴方向。
   /// </summary>
   public MatrixArrangeDirection Direction { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 矩阵编号起始角。
   /// </summary>
   public MatrixStartCorner StartCorner { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 可选排列方向。
   /// </summary>
   public IReadOnlyList<MagazineDirectionItem> Directions { get; } = new[]
   { new MagazineDirectionItem(MatrixArrangeDirection.RowFirst, BarChip.Language.LangService.Instance.GetValue("UiHorizontal")), new MagazineDirectionItem(MatrixArrangeDirection.ColumnFirst, BarChip.Language.LangService.Instance.GetValue("UiVertical")) };
   /// <summary>
   /// 可选择的起始角。
   /// </summary>
   public IReadOnlyList<MagazineCornerItem> Corners { get; } = new[]
   { new MagazineCornerItem(MatrixStartCorner.TopLeft, BarChip.Language.LangService.Instance.GetValue("UiTopLeft2")), new MagazineCornerItem(MatrixStartCorner.TopRight, BarChip.Language.LangService.Instance.GetValue("UiTopRight2")),
     new MagazineCornerItem(MatrixStartCorner.BottomLeft, BarChip.Language.LangService.Instance.GetValue("UiBottomLeft2")), new MagazineCornerItem(MatrixStartCorner.BottomRight, BarChip.Language.LangService.Instance.GetValue("UiBottomRight2")) };
   /// <summary>
   /// 容量。
   /// </summary>
   public int Capacity => int.TryParse(Rows, out var rows) && rows is >= 1 and <= 100
      && int.TryParse(Columns, out var columns) && columns is >= 1 and <= 100 ? rows * columns : 0;
   /// <summary>
   /// 更新容量。
   /// </summary>
   private void UpdateCapacity()
   {
      if (Capacity > 0)
      {
         if (int.TryParse(Total, out var total) && total == _lastCapacity) Total = Capacity.ToString();
         _lastCapacity = Capacity;
      }
      RaisePropertyChanged(nameof(Capacity));
   }
   /// <summary>
   /// 列数输入。
   /// </summary>
   public int ColumnsValue => int.Parse(Columns);
   /// <summary>
   /// 行数输入。
   /// </summary>
   public int RowsValue => int.Parse(Rows);
   /// <summary>
   /// 芯片数量输入。
   /// </summary>
   public int ChipsValue => int.Parse(Chips);
   /// <summary>
   /// 总数量显示值。
   /// </summary>
   public int TotalValue => int.Parse(Total);
   /// <summary>
   /// 创建类型。
   /// </summary>
   /// <returns>根据当前输入创建的料盒类型配置。</returns>
   public MagazineTypeCondition CreateType() => new() { Id = Id, Name = Name.Trim(), Rows = RowsValue, Columns = ColumnsValue,
      SlotCount = TotalValue, Direction = Direction, StartCorner = StartCorner };
   /// <summary>
   /// 是否只读。
   /// </summary>
   public bool IsReadOnly { get; internal set { if (SetProperty(ref field, value)) RefreshCommands(); } }
   /// <summary>
   /// 是否允许编辑。
   /// </summary>
   public bool CanEdit => !IsReadOnly && !IsSaving;
   /// <summary>
   /// 是否正在保存。
   /// </summary>
   public bool IsSaving { get; private set => SetProperty(ref field, value); }
   /// <summary>
   /// 错误说明。
   /// </summary>
   public string ErrorMessage { get; private set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 操作结果。
   /// </summary>
   public bool Result { get; set; }
   /// <summary>
   /// 关闭窗口的回调。
   /// </summary>
   public Action? CloseAction { get; set; }
   /// <summary>
   /// 判断当前状态是否允许关闭。
   /// </summary>
   /// <returns>当前状态是否允许关闭的判断结果。</returns>
   private bool CanClose() => !IsSaving;
   /// <summary>
   /// 取消生产设置编辑并关闭对话框。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanClose))]
   private void Close() { Result = false; CloseAction?.Invoke(); }
   /// <summary>
   /// 异步保存当前编辑内容。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   [RelayCommand(CanExecute = nameof(CanEdit))]
   private async Task SaveAsync()
   {
      if (!CanEdit) return;
      if (!int.TryParse(Columns, out _) || !int.TryParse(Rows, out _) || !int.TryParse(Total, out _))
      { ErrorMessage = BarChip.Language.LangService.Instance.GetValue("UiRowsColumnsAndTotalSlotsMustBeIntegers"); return; }
      if (!int.TryParse(Chips, out var chips) || chips is < 1 or > 1000)
      { ErrorMessage = BarChip.Language.LangService.Instance.GetValue("UiChipsPerBarMustBeBetween1And1000"); return; }
      try { CreateType().Validate(); }
      catch (Exception ex) { ErrorMessage = ex.Message; return; }
      IsSaving = true; Result = false; ErrorMessage = ""; RefreshCommands();
      try { await _save(this); Result = true; }
      catch (Exception ex) { ErrorMessage = ex.GetBaseException().Message; }
      finally { IsSaving = false; RefreshCommands(); }
      if (Result) CloseAction?.Invoke();
   }
   /// <summary>
   /// 刷新命令可执行状态。
   /// </summary>
   private void RefreshCommands()
   {
      RaisePropertyChanged(nameof(CanEdit)); SaveCommand.NotifyCanExecuteChanged(); CloseCommand.NotifyCanExecuteChanged();
   }
}

/// <summary>
/// 料盒排列方向的选项。
/// </summary>
/// <param name="Value">当前值。</param>
/// <param name="Name">名称。</param>
public sealed record MagazineDirectionItem(MatrixArrangeDirection Value, string Name);
/// <summary>
/// 料盒编号起始角的选项。
/// </summary>
/// <param name="Value">当前值。</param>
/// <param name="Name">名称。</param>
public sealed record MagazineCornerItem(MatrixStartCorner Value, string Name);
