using BarChip.Common.Enums;

namespace BarChip.Common.Models;

public class FuncItem
{
   public string? Description { get; set; }
   public FuncMode FuncMode { get; set; }
}


public class AddFunItem
{
   public string? Description { get; set; }

   public FuncAddMode AddMode { get; set; }
}
