using System.IO;
using BarChip.View.Uc.UcMatrix;
using Prism.Mvvm;

namespace BarChip.View.Conditions;

/// <summary>
/// 上料盒规格；孔号从指定角按行或列依次排列。
/// </summary>
public sealed class MagazineTypeCondition : BindableBase
{
   /// <summary>
   /// 稳定标识。
   /// </summary>
   public Guid Id { get; set; } = Guid.NewGuid();
   /// <summary>
   /// 名称。
   /// </summary>
   public string Name { get; set => SetProperty(ref field, value); } = Language.LangService.Instance.GetValue("UiDefaultMagazine");
   /// <summary>
   /// 行集合。
   /// </summary>
   public int Rows { get; set; } = 17;
   /// <summary>
   /// 列集合。
   /// </summary>
   public int Columns { get; set; } = 2;
   /// <summary>
   /// 料盒槽位数量。
   /// </summary>
   public int SlotCount { get; set; } = 34;
   /// <summary>该料盒规格中每根 Bar 的 Chip 数量，与槽位布局一起保存。</summary>
   public int ChipsPerBar { get; set; } = 24;
   /// <summary>
   /// 坐标轴方向。
   /// </summary>
   public MatrixArrangeDirection Direction { get; set; } = MatrixArrangeDirection.ColumnFirst;
   /// <summary>
   /// 矩阵编号起始角。
   /// </summary>
   public MatrixStartCorner StartCorner { get; set; } = MatrixStartCorner.TopLeft;

   /// <summary>
   /// 检查配置的内容和引用是否有效。
   /// </summary>
   public void Validate()
   {
      if (Id == Guid.Empty || string.IsNullOrWhiteSpace(Name) || Name.Trim().Length > 40)
         throw new InvalidDataException(Language.LangService.Instance.GetValue("UiMagazineNameIsRequiredAndCannotExceed40Characters"));
      if (Rows is < 1 or > 100 || Columns is < 1 or > 100)
         throw new InvalidDataException(Language.LangService.Instance.GetValue("UiRowsAndColumnsMustBeBetween1And100"));
      if (SlotCount < 1 || SlotCount > Math.Min(1000, Rows * Columns))
         throw new InvalidDataException(Language.LangService.Instance.GetValue("UiTotalSlotsMustBe11000AndNoMore"));
      if (ChipsPerBar is < 1 or > 1000)
         throw new InvalidDataException(Language.LangService.Instance.GetValue("UiChipsPerBarMustBeBetween1And1000"));
      if (!Enum.IsDefined(typeof(MatrixArrangeDirection), Direction) || !Enum.IsDefined(typeof(MatrixStartCorner), StartCorner))
         throw new InvalidDataException(Language.LangService.Instance.GetValue("UiInvalidMagazineArrangementOrOrigin"));
   }

   /// <summary>
   /// 判断两份料盒配置的排列布局是否一致。
   /// </summary>
   /// <param name="other">用于比较的另一份配置。</param>
   /// <returns>两份料盒配置的排列布局是否一致的判断结果。</returns>
   public bool HasSameLayout(MagazineTypeCondition other) =>
      (Rows, Columns, SlotCount, ChipsPerBar, Direction, StartCorner) == (other.Rows, other.Columns, other.SlotCount, other.ChipsPerBar, other.Direction, other.StartCorner);
}
