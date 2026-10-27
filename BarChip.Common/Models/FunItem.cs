using BarChip.Common.Enums;

namespace BarChip.Common.Models;

public class FuncItem
{
   /// <summary>
   /// 描述信息。
   /// </summary>
   public string? Description { get; set; }
   /// <summary>
   /// 计算方法。
   /// </summary>
   public FuncMode FuncMode { get; set; }
}


public class AddFunItem
{
   /// <summary>
   /// 描述信息。
   /// </summary>
   public string? Description { get; set; }

   /// <summary>
   /// 参数添加方式。
   /// </summary>
   public FuncAddMode AddMode { get; set; }
}
