namespace BarChip.Common.Models;

public class ConditionBaseItem
{
   public string? Name { get; set; }

   public int Index { get; set; }

   public AddFunItem? AddFunItem { get; set; }

   public bool DisplayIndex { get; set; } = false;
}

/// <summary>
/// 单值不带Ith
/// </summary>
public class CustomConditionItem : ConditionBaseItem
{
   public double Value { get; set; }
}

/// <summary>
/// 简易项  只有开始和结束两个值
/// </summary>
public class SimpleConditionItem : ConditionBaseItem
{
   public double? Start { get; set; } = 0d;

   public double? End { get; set; } = 0d;
}


/// <summary>
/// 开始和结束两值都带Ith
/// </summary>
public class ExtendConditionItem : SimpleConditionItem
{
   public bool IthStartEnable { get; set; }

   public bool IthEndEnable { get; set; }
}

/// <summary>
/// 单值带Ith
/// </summary>
public class SingleConditionWithIth : CustomConditionItem
{
   public bool IthEnable { get; set; }
}