namespace BarChip.Common.Models;

public class ConditionBaseItem : PointConditionBase
{
   private AddFunItem? _addFunItem;

   /// <summary>
   /// 从零开始的索引。
   /// </summary>
   public int Index { get; set; }

   /// <summary>
   /// 添加算法项的配置。
   /// </summary>
   public AddFunItem? AddFunItem { get => _addFunItem; set => Set(ref _addFunItem, value); }

   /// <summary>
   /// 界面显示的序号。
   /// </summary>
   public bool ShowIndex { get; set; } = false;

}

/// <summary>
/// 单值不带Ith
/// </summary>
public class CustomConditionItem : ConditionBaseItem
{
   /// <summary>单点条件负责自身的显示语义，导出器不识别光谱专用字段。</summary>
   public override string Describe() => (this is SingleConditionWithIth { IthEnable: true } ? "ITH" + (Value >= 0 ? "+" : "") : "")
      + Value.ToString("G", System.Globalization.CultureInfo.InvariantCulture)
      + (AddFunItem?.AddMode == Enums.FuncAddMode.SpecifiedPower ? "mW" : "mA");

   private double _value;
   /// <summary>
   /// 当前值。
   /// </summary>
   public double Value { get => _value; set => Set(ref _value, value); }
}

/// <summary>
/// 简易项  只有开始和结束两个值
/// </summary>
public class SimpleConditionItem : ConditionBaseItem
{
   /// <summary>
   /// 起始值。
   /// </summary>
   public double? Start { get; set; } = 0d;

   /// <summary>
   /// 结束值。
   /// </summary>
   public double? End { get; set; } = 0d;
}


/// <summary>
/// 开始和结束两值都带Ith
/// </summary>
public class ExtendConditionItem : SimpleConditionItem
{
   /// <summary>
   /// 是否以阈值电流作为区间起点。
   /// </summary>
   public bool IthStartEnable { get; set; }

   /// <summary>
   /// 是否以阈值电流作为区间终点。
   /// </summary>
   public bool IthEndEnable { get; set; }
}

/// <summary>
/// 单值带Ith
/// </summary>
public class SingleConditionWithIth : CustomConditionItem
{
   private bool _ithEnable;
   /// <summary>
   /// 是否启用阈值电流修正。
   /// </summary>
   public bool IthEnable { get => _ithEnable; set => Set(ref _ithEnable, value); }
}
