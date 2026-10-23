namespace BarChip.Common.Models;

public class ConditionBaseItem : System.ComponentModel.INotifyPropertyChanged, IGradePoint
{
   private string? _name;
   private Guid _pointId = Guid.NewGuid();
   private AddFunItem? _addFunItem;
   public Guid PointId { get => _pointId; set => Set(ref _pointId, value); }
   public string? Name { get => _name; set => Set(ref _name, value); }

   public int Index { get; set; }

   public AddFunItem? AddFunItem { get => _addFunItem; set => Set(ref _addFunItem, value); }

   public bool DisplayIndex { get; set; } = false;

   public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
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
   public double Value { get => _value; set => Set(ref _value, value); }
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
   private bool _ithEnable;
   public bool IthEnable { get => _ithEnable; set => Set(ref _ithEnable, value); }
}
