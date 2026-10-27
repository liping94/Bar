namespace BarChip.Common.Models;

public class ConditionBaseItem : System.ComponentModel.INotifyPropertyChanged, IGradePoint
{
   private string? _name;
   private Guid _pointId = Guid.NewGuid();
   private AddFunItem? _addFunItem;
   /// <summary>
   /// 测量点的稳定标识。
   /// </summary>
   public Guid PointId { get => _pointId; set => Set(ref _pointId, value); }
   /// <summary>
   /// 名称。
   /// </summary>
   public string? Name { get => _name; set => Set(ref _name, value); }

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
   public bool DisplayIndex { get; set; } = false;

   public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
   /// <summary>
   /// 设置指定属性或配置的值。
   /// </summary>
   /// <param name="field">字段。</param>
   /// <param name="value">待处理的值。</param>
   /// <param name="name">名称。</param>
   protected void Set<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
   {
      if (EqualityComparer<T>.Default.Equals(field, value)) return;
      field = value; PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));
   }
}

/// <summary>
/// 单值不带Ith
/// </summary>
public class CustomConditionItem : ConditionBaseItem
{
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
