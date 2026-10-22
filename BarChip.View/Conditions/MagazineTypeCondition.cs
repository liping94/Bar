using System.IO;
using BarChip.View.Uc.UcMatrix;
using Prism.Mvvm;

namespace BarChip.View.Conditions;

/// <summary>上料盒规格；孔号从指定角按行或列依次排列。</summary>
public sealed class MagazineTypeCondition : BindableBase
{
   public Guid Id { get; set; } = Guid.NewGuid();
   public string Name { get; set => SetProperty(ref field, value); } = "默认料盒";
   public int Rows { get; set; } = 17;
   public int Columns { get; set; } = 2;
   public int SlotCount { get; set; } = 34;
   public MatrixArrangeDirection Direction { get; set; } = MatrixArrangeDirection.ColumnFirst;
   public MatrixStartCorner StartCorner { get; set; } = MatrixStartCorner.TopLeft;

   public void Validate()
   {
      if (Id == Guid.Empty || string.IsNullOrWhiteSpace(Name) || Name.Trim().Length > 40)
         throw new InvalidDataException("料盒名称不能为空，且不能超过 40 个字符。");
      if (Rows is < 1 or > 100 || Columns is < 1 or > 100)
         throw new InvalidDataException("行数和列数应为 1–100。");
      if (SlotCount < 1 || SlotCount > Math.Min(1000, Rows * Columns))
         throw new InvalidDataException("总孔位应为 1–1000，且不能超过行数 × 列数。");
      if (!Enum.IsDefined(typeof(MatrixArrangeDirection), Direction) || !Enum.IsDefined(typeof(MatrixStartCorner), StartCorner))
         throw new InvalidDataException("料盒排列方式或起点无效。");
   }

   public bool HasSameLayout(MagazineTypeCondition other) =>
      (Rows, Columns, SlotCount, Direction, StartCorner) == (other.Rows, other.Columns, other.SlotCount, other.Direction, other.StartCorner);
}
