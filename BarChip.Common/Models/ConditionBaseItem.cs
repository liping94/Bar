namespace BarChip.Common.Models;

using BarChip.Common.Models.Conditions;
using Newtonsoft.Json;

public class ConditionBaseItem : PointConditionBase
{
   private AddFunItem? _addFunItem;
   private int _index;
   private LinearCompensation _compensation = LinearCompensation.Identity;

   /// <summary>
   /// 从零开始的索引。
   /// </summary>
   public int Index { get => _index; set => Set(ref _index, value); }

   /// <summary>
   /// 添加算法项的配置。
   /// </summary>
   public AddFunItem? AddFunItem { get => _addFunItem; set => Set(ref _addFunItem, value); }

   /// <summary>计量点的结果补偿，独立于取点条件。</summary>
   // 读取时创建新记录，避免将配置值写入各点共用的默认实例。
   [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
   public LinearCompensation Compensation
   {
      get => _compensation;
      set => Set(ref _compensation, value ?? LinearCompensation.Identity);
   }

   /// <summary>默认值等同于原结果，配置文件只需记录实际设定的补偿。</summary>
   public bool ShouldSerializeCompensation() => _compensation != LinearCompensation.Identity;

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
   private const string CurrentUnit = "mA";

   public override string Describe() => DescribeValue(Value);

   /// <summary>使用当前测点模式显示指定值，供正式配置与模拟预览共用。</summary>
   public string DescribeValue(double value)
   {
      var (_, unit, usesIth) = ValuePresentation();
      var offset = usesIth ? "ITH" + (value >= 0 ? "+" : "") : "";
      return offset + value.ToString("G", System.Globalization.CultureInfo.InvariantCulture) + unit;
   }

   public override (string Name, string DisplayName, string Unit) DescribeCsvField(CsvTemplateConditionMember field)
   {
      if (field.Path != nameof(Value)) return base.DescribeCsvField(field);
      var (label, unit, _) = ValuePresentation();
      return label is null ? base.DescribeCsvField(field) : (label, label, unit);
   }

   protected virtual bool UsesIthOffset => false;

   private (string? Label, string Unit, bool UsesIth) ValuePresentation() => AddFunItem?.AddMode switch
   {
      Enums.FuncAddMode.SpecifiedPower => ("EaPointTargetPower", "mW", false),
      Enums.FuncAddMode.SpecifiedVoltage => ("CsvWorkspaceFixedVoltage", "V", false),
      _ when UsesIthOffset => ("CsvWorkspaceIthOffset", CurrentUnit, true),
      _ => (null, CurrentUnit, false)
   };

   private double _value;
   /// <summary>
   /// 当前值。
   /// </summary>
   [CsvTemplateField("CsvWorkspaceFixedCurrent", Id = "Value", Unit = CurrentUnit)]
   public double Value { get => _value; set => Set(ref _value, value); }
}

/// <summary>
/// 简易项  只有开始和结束两个值
/// </summary>
public class SimpleConditionItem : ConditionBaseItem
{
   private double? _start = 0d;
   private double? _end = 0d;
   /// <summary>
   /// 起始值。
   /// </summary>
   public double? Start { get => _start; set => Set(ref _start, value); }

   /// <summary>
   /// 结束值。
   /// </summary>
   public double? End { get => _end; set => Set(ref _end, value); }
}


/// <summary>
/// 开始和结束两值都带Ith
/// </summary>
public class ExtendConditionItem : SimpleConditionItem
{
   private bool _ithStartEnable;
   private bool _ithEndEnable;
   /// <summary>
   /// 是否以阈值电流作为区间起点。
   /// </summary>
   public bool IthStartEnable { get => _ithStartEnable; set => Set(ref _ithStartEnable, value); }

   /// <summary>
   /// 是否以阈值电流作为区间终点。
   /// </summary>
   public bool IthEndEnable { get => _ithEndEnable; set => Set(ref _ithEndEnable, value); }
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

   protected override bool UsesIthOffset => IthEnable;
}
