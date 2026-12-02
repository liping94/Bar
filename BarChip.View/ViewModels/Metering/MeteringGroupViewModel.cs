using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Language;
using BarChip.Share.Localization;
using BarChip.View.Conditions;
using BarChip.View.Uc.UcMetering.ViewModels;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace BarChip.View.ViewModels.Metering;

/// <summary>一个计量类别的编辑适配器，不增加配置层级。</summary>
public sealed class MeteringGroupViewModel : LocalizedBindableBase, IDisposable
{
   private readonly CalcBaseViewModel _editor;
   private readonly string _titleKey;
   private readonly string _pointNamePrefix;
   private readonly Action? _pointChanged;
   private ObservableCollection<ConditionBaseItem> _items;
   private bool _disposed;

   public MeteringGroupViewModel(CalcBaseViewModel editor, string titleKey, string symbol,
      string? pointNamePrefix = null, Action? pointChanged = null, bool usesFixedIndexes = false)
   {
      _editor = editor;
      _titleKey = titleKey;
      _pointNamePrefix = pointNamePrefix ?? editor.Condition.Type.ToString();
      _pointChanged = pointChanged;
      UsesFixedIndexes = usesFixedIndexes;
      Symbol = symbol;
      _items = Condition.ConditionItems;
      LoadPoints();
      _items.CollectionChanged += OnItemsChanged;
      Condition.PropertyChanged += OnConditionChanged;
   }

   public ConditionItem Condition => _editor.Condition;
   public string Symbol { get; }
   [LocalizedProperty] public string Title => LangService.Instance.GetValue(_titleKey);
   public ObservableCollection<MeteringPointViewModel> Points { get; } = [];
   public ObservableCollection<AddFunItem> Modes => _editor.AddFunItems;
   public ObservableCollection<FuncItem> Algorithms => _editor.FuncItems;
   public bool HasAlgorithm => _editor.HasFunction;
   public bool UsesFixedIndexes { get; }
   public int Count => Points.Count;
   public int LastIndex => Math.Max(0, Count - 1);
   internal void NotifyPointChanged() => _pointChanged?.Invoke();
   [LocalizedProperty] public string AlgorithmText => LangService.Instance.TranslateDisplay(Condition.Func?.Description ?? "—");

   public FuncItem? SelectedAlgorithm
   {
      get => Condition.Func;
      set => Condition.Func = value;
   }

   public MeteringPointViewModel? SelectedPoint
   {
      get;
      set => SetProperty(ref field, value);
   }

   /// <summary>默认名独立于排序位置；删除、移动和改名均不重写已有点名。</summary>
   public void Add(AddFunItem mode)
   {
      if (_disposed || !Modes.Contains(mode))
         return;
      InsertPoint(CreatePoint(mode));
   }

   // 新增光谱点先编辑独立的配置对象，确认时才改变工位集合。
   internal MeteringPointViewModel CreatePointDraft(AddFunItem mode) =>
      new(this, CreatePoint(mode), isDraft: true);

   internal void CommitPointDraft(MeteringPointViewModel draft)
   {
      if (!_disposed && draft.IsDraft && draft.Group == this && !_items.Contains(draft.Model))
         InsertPoint(draft.Model);
   }

   internal bool CommitPointEditDraft(MeteringPointViewModel original, MeteringPointViewModel draft)
   {
      if (_disposed || original.IsDraft || !Points.Contains(original) || !draft.IsDraft || draft.Group != this
          || _items.Contains(draft.Model))
         return false;

      // 确认时替换保存对象，并保留原行包装器与选中状态。
      var originalModel = original.Model;
      if (UsesFixedIndexes)
         foreach (var occupied in _items.Where(item => item != originalModel && item.Index == draft.Index).ToArray())
            _items.Remove(occupied);

      var originalIndex = _items.IndexOf(originalModel);
      if (originalIndex < 0)
         return false;
      _items[originalIndex] = draft.Model;

      if (UsesFixedIndexes)
      {
         var targetIndex = _items.Count(item => item.Index < draft.Index);
         var currentIndex = _items.IndexOf(draft.Model);
         if (currentIndex != targetIndex)
            _items.Move(currentIndex, targetIndex);
      }

      SelectedPoint = original;
      return true;
   }

   private ConditionBaseItem CreatePoint(AddFunItem mode)
   {
      var point = _editor.GenerateItem(mode);
      var names = _items.Select(item => item.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
      var suffix = 0;
      while (names.Contains($"{_pointNamePrefix}{suffix}"))
         suffix++;
      point.Name = $"{_pointNamePrefix}{suffix}";
      point.Index = UsesFixedIndexes ? NextFixedIndex() : _items.Count;
      return point;
   }

   private void InsertPoint(ConditionBaseItem point)
   {
      var position = _items.Count;
      if (UsesFixedIndexes)
      {
         RemovePointsAtIndex(point, point.Index);
         position = _items.Count(item => item.Index < point.Index);
      }
      _items.Insert(position, point);
      SelectedPoint = Points[position];
   }

   private int NextFixedIndex()
   {
      var last = Math.Max(-1, _items.Select(item => item.Index).DefaultIfEmpty(-1).Max());
      if (last < int.MaxValue)
         return last + 1;
      var used = _items.Select(item => item.Index).ToHashSet();
      var index = 0;
      while (used.Contains(index))
         index++;
      return index;
   }

   public void Remove(MeteringPointViewModel point)
   {
      if (!_disposed && Points.Contains(point))
         _items.Remove(point.Model);
   }

   /// <summary>同时移动保存集合并重排索引，运行计划按集合枚举时也取得相同顺序。</summary>
   public void Move(MeteringPointViewModel point, int target)
   {
      if (_disposed || !Points.Contains(point) || target < 0 || target >= Count)
         return;
      var current = _items.IndexOf(point.Model);
      if (current != target)
         _items.Move(current, target);
      SelectedPoint = point;
   }

   internal void ChangeIndex(MeteringPointViewModel row, int index)
   {
      if (!UsesFixedIndexes)
      {
         Move(row, index);
         return;
      }
      if (_disposed || row.Index == index || (!row.IsDraft && !Points.Contains(row)))
         return;
      if (index < 0)
         throw new ArgumentOutOfRangeException(nameof(index), LangService.Instance.GetValue("SpectralIndexInvalid"));

      var point = row.Model;
      if (row.IsDraft)
      {
         point.Index = index;
         return;
      }

      // 已保存的点改索引时立即替换占用点；新增草稿只在确认时替换。
      RemovePointsAtIndex(point, index);
      var position = _items.Count(item => item != point && item.Index < index);
      point.Index = index;
      var current = _items.IndexOf(point);
      if (current != position)
         _items.Move(current, position);
      SelectedPoint = row;
   }

   private void RemovePointsAtIndex(ConditionBaseItem point, int index)
   {
      foreach (var occupied in _items.Where(item => item != point && item.Index == index).ToArray())
         _items.Remove(occupied);
   }

   /// <summary>切换条件类型时保留身份和名称，只替换原来支持的条件 DTO。</summary>
   internal void ChangeMode(MeteringPointViewModel row, AddFunItem mode)
   {
      if (_disposed || (!row.IsDraft && !Points.Contains(row)) || !Modes.Contains(mode) || row.Model.AddFunItem?.AddMode == mode.AddMode)
         return;
      var old = row.Model;
      // 两种光谱取点条件共用同一个 DTO，切换时保留点上的覆盖值和补偿。
      if (old is SpectralPointCondition)
      {
         old.AddFunItem = mode;
         return;
      }

      var replacement = _editor.GenerateItem(mode);
      replacement.PointId = old.PointId;
      replacement.Name = old.Name;
      replacement.Index = old.Index;
      replacement.ShowIndex = old.ShowIndex;
      // 补偿属于点的输出，改变输入条件类型时随稳定点身份保留。
      replacement.Compensation = old.Compensation;
      var start = old is SimpleConditionItem range ? range.Start : (old as CustomConditionItem)?.Value;
      if (replacement is SimpleConditionItem newRange)
      {
         newRange.Start = start ?? 0;
         newRange.End = old is SimpleConditionItem oldRange ? oldRange.End : start ?? 0;
         if (newRange is ExtendConditionItem extended && old is ExtendConditionItem oldExtended)
         {
            extended.IthStartEnable = oldExtended.IthStartEnable;
            extended.IthEndEnable = oldExtended.IthEndEnable;
         }
      }
      else if (replacement is CustomConditionItem single)
      {
         single.Value = start ?? 0;
         if (single is SingleConditionWithIth withIth && old is SingleConditionWithIth oldWithIth)
            withIth.IthEnable = oldWithIth.IthEnable;
      }
      if (row.IsDraft)
         row.ReplaceModel(replacement);
      else
         _items[_items.IndexOf(old)] = replacement;
   }

   private void LoadPoints()
   {
      // 保存集合与表格使用同一索引顺序；光谱固定索引可以留空号。
      var ordered = _items.OrderBy(point => point.Index).ToArray();
      for (var index = 0; index < ordered.Length; index++)
      {
         var current = _items.IndexOf(ordered[index]);
         if (current != index)
            _items.Move(current, index);
         Points.Add(new(this, ordered[index]));
      }
      RefreshOrder();
      SelectedPoint = Points.FirstOrDefault();
   }

   private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
   {
      var previous = SelectedPoint;
      var position = previous is null ? 0 : Points.IndexOf(previous);
      switch (e.Action)
      {
         case NotifyCollectionChangedAction.Add:
            for (var i = 0; i < e.NewItems!.Count; i++)
               Points.Insert(e.NewStartingIndex + i, new(this, (ConditionBaseItem)e.NewItems[i]!));
            break;
         case NotifyCollectionChangedAction.Remove:
            for (var i = 0; i < e.OldItems!.Count; i++)
            {
               Points[e.OldStartingIndex].Dispose();
               Points.RemoveAt(e.OldStartingIndex);
            }
            break;
         case NotifyCollectionChangedAction.Move:
            Points.Move(e.OldStartingIndex, e.NewStartingIndex);
            break;
         case NotifyCollectionChangedAction.Replace:
            for (var i = 0; i < e.NewItems!.Count; i++)
               Points[e.NewStartingIndex + i].ReplaceModel((ConditionBaseItem)e.NewItems[i]!);
            break;
         default:
            ClearPoints();
            LoadPoints();
            break;
      }
      RefreshOrder();
      if (previous is null || !Points.Contains(previous))
         SelectedPoint = Points.Count == 0 ? null : Points[Math.Clamp(position, 0, Points.Count - 1)];
   }

   private void RefreshOrder()
   {
      for (var index = 0; index < Points.Count; index++)
      {
         if (!UsesFixedIndexes)
            Points[index].Model.Index = index;
         Points[index].RefreshOrder();
      }
      RaisePropertyChanged(nameof(Count));
      RaisePropertyChanged(nameof(LastIndex));
   }

   private void OnConditionChanged(object? sender, PropertyChangedEventArgs e)
   {
      if (e.PropertyName == nameof(ConditionItem.Func))
      {
         RaisePropertyChanged(nameof(SelectedAlgorithm));
         RaisePropertyChanged(nameof(AlgorithmText));
         foreach (var row in Points)
            row.RefreshAlgorithm();
      }
      else if (e.PropertyName == nameof(ConditionItem.ConditionItems))
      {
         _items.CollectionChanged -= OnItemsChanged;
         ClearPoints();
         _items = Condition.ConditionItems;
         LoadPoints();
         _items.CollectionChanged += OnItemsChanged;
      }
   }

   private void ClearPoints()
   {
      SelectedPoint = null;
      foreach (var point in Points)
         point.Dispose();
      Points.Clear();
   }

   public void Dispose()
   {
      if (_disposed)
         return;
      _disposed = true;
      _items.CollectionChanged -= OnItemsChanged;
      Condition.PropertyChanged -= OnConditionChanged;
      ClearPoints();
   }
}
