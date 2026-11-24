using BarChip.Common.Models;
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
   private ObservableCollection<ConditionBaseItem> _items;
   private bool _disposed;

   public MeteringGroupViewModel(CalcBaseViewModel editor, string titleKey, string symbol)
   {
      _editor = editor;
      _titleKey = titleKey;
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
   public int Count => Points.Count;
   public int LastIndex => Math.Max(0, Count - 1);
   public bool IsEmpty => Count == 0;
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
      var point = _editor.GenerateItem(mode);
      var names = _items.Select(item => item.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
      var suffix = 0;
      while (names.Contains($"{Condition.Type}{suffix}"))
         suffix++;
      point.Name = $"{Condition.Type}{suffix}";
      point.Index = _items.Count;
      _items.Add(point);
      SelectedPoint = Points[^1];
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

   /// <summary>切换条件类型时保留身份和名称，只替换原来支持的条件 DTO。</summary>
   internal void ChangeMode(MeteringPointViewModel row, AddFunItem mode)
   {
      if (_disposed || !Points.Contains(row) || !Modes.Contains(mode) || row.Model.AddFunItem?.AddMode == mode.AddMode)
         return;
      var old = row.Model;
      var replacement = _editor.GenerateItem(mode);
      replacement.PointId = old.PointId;
      replacement.Name = old.Name;
      replacement.Index = old.Index;
      replacement.ShowIndex = old.ShowIndex;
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
      _items[_items.IndexOf(old)] = replacement;
   }

   private void LoadPoints()
   {
      // 既有 Index 是本类别内的零起始顺序；集合与索引保持一致，不依赖表头排序。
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
         Points[index].Model.Index = index;
         Points[index].RefreshOrder();
      }
      RaisePropertyChanged(nameof(Count));
      RaisePropertyChanged(nameof(LastIndex));
      RaisePropertyChanged(nameof(IsEmpty));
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
