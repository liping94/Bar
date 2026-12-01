namespace BarChip.View.Uc.UcMatrix;

/// <summary>按排列方向与起始角，将零基编号转换为从左上角起算的零基坐标。</summary>
internal static class MatrixLayout
{
   internal static (int Row, int Column) GetCellPosition(int index, int rows, int columns,
      MatrixArrangeDirection direction, MatrixStartCorner startCorner)
   {
      var (row, column) = direction == MatrixArrangeDirection.RowFirst
         ? (index / columns, index % columns)
         : (index % rows, index / rows);

      return startCorner switch
      {
         MatrixStartCorner.TopRight => (row, columns - 1 - column),
         MatrixStartCorner.BottomLeft => (rows - 1 - row, column),
         MatrixStartCorner.BottomRight => (rows - 1 - row, columns - 1 - column),
         _ => (row, column)
      };
   }
}
