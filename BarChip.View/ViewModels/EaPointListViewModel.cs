using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using BarChip.Common.Models.Conditions;
using BarChip.Language;
using BarChip.Share.Localization;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;

namespace BarChip.View.ViewModels;

/// <summary>筛选和详情跟随当前工位，配置集合保存全表顺序。</summary>
public sealed partial class EaPointListViewModel : LocalizedBindableBase
{
   private readonly EaCondition _condition;
   private readonly Action _changed;
   private readonly Func<bool> _isCurrent;
   private readonly ObservableCollection<EaPointRow> _rows;
   private bool _refreshing;
   private EaPointGroup _selectedGroup;

   internal EaPointListViewModel(EaCondition condition, Action changed, Func<bool> isCurrent)
   {
      _condition = condition;
      _changed = changed;
      _isCurrent = isCurrent;
      _rows = new(condition.Points.Select(point => new EaPointRow(this, point)));
      _selectedGroup = Groups[0];
      Points = CollectionViewSource.GetDefaultView(_rows);
      Points.Filter = item => item is EaPointRow row && IsVisible(row);
      RefreshRows();
      SelectedPoint = _rows.FirstOrDefault();
   }

   public IReadOnlyList<EaPointGroup> Groups { get; } =
   [
      new(EaPointCategory.All, "EaPointAll"),
      new(EaPointCategory.Fixed, "EaPointFixed"),
      new(EaPointCategory.Curve, "EaPointCurve"),
      new(EaPointCategory.Calculation, "EaPointCalculated")
   ];

   public ICollectionView Points { get; }
   internal int Count => _rows.Count;
   public IReadOnlyList<EaPointType> AddTypes => EaPointType.All
      .Where(type => SelectedGroup.Category == EaPointCategory.All || type.Category == SelectedGroup.Category).ToArray();

   public EaPointGroup SelectedGroup
   {
      get => _selectedGroup;
      set
      {
         if (value is null || !SetProperty(ref _selectedGroup, value)) return;
         IsAddMenuOpen = false;
         var selection = SelectedPoint;
         UpdateRows(Points.Refresh);
         SelectedPoint = selection is not null && IsVisible(selection) ? selection : Points.Cast<EaPointRow>().FirstOrDefault();
         RaisePropertyChanged(nameof(SelectedPoint));
         RaisePropertyChanged(nameof(AddTypes));
      }
   }

   public EaPointRow? SelectedPoint
   {
      get;
      set
      {
         if (_refreshing || !SetProperty(ref field, value)) return;
         Editor = value is null ? null : new EaPointEditor(this, value);
         RaisePropertyChanged(nameof(IsPointEditorOpen));
         ClosePointEditorCommand.NotifyCanExecuteChanged();
      }
   }

   public EaPointEditor? Editor { get; private set => SetProperty(ref field, value); }
   public bool IsPointEditorOpen => SelectedPoint is not null;
   public bool IsAddMenuOpen { get; set => SetProperty(ref field, value); }

   internal int IndexOf(EaPointRow row) => _rows.IndexOf(row);
   internal bool IsReferenced(Guid id) => _condition.IsPointReferenced(id);
   internal (string Field, string MessageKey)? GetPointIssue(EaPointCondition point) => _condition.GetPointIssue(point);
   internal string PowerName(Guid? id) => _condition.Points.FirstOrDefault(point => point.PointId == id)?.Name ?? "—";
   internal IReadOnlyList<EaPointOption> PowerOptions(Guid except) => _condition.Points
      .Where(point => point.Kind == EaPointKind.Po && point.PointId != except)
      .Select(point => new EaPointOption(point.PointId, point.Name ?? "—")).ToArray();

   private bool IsVisible(EaPointRow row) => SelectedGroup.Category == EaPointCategory.All || row.Category == SelectedGroup.Category;

   [RelayCommand]
   private void ToggleAddMenu() => IsAddMenuOpen = !IsAddMenuOpen;

   [RelayCommand(CanExecute = nameof(IsPointEditorOpen))]
   internal void ClosePointEditor() => SelectedPoint = null;

   [RelayCommand]
   private void AddPoint(EaPointType? type)
   {
      if (type is null || !AddTypes.Contains(type)) return;
      IsAddMenuOpen = false;
      var point = type.Create();
      point.Name = NextName(type.Prefix);
      InsertPoint(point);
   }

   private void InsertPoint(EaPointCondition point)
   {
      var row = new EaPointRow(this, point);
      UpdateRows(() =>
      {
         _condition.Points.Add(point);
         _rows.Add(row);
      });
      SelectedPoint = row;
      RaisePropertyChanged(nameof(SelectedPoint));
      _changed();
   }

   private string NextName(string prefix)
   {
      var index = 1;
      while (_condition.Points.Any(point => string.Equals(point.Name, $"{prefix}{index}", StringComparison.OrdinalIgnoreCase)))
         index++;
      return $"{prefix}{index}";
   }

   internal void UpdatePoint(EaPointEditor editor, EaPointCondition point)
   {
      if (_refreshing || Editor != editor || editor.Row.Index < 0) return;
      var row = editor.Row;
      var previousCategory = row.Category;
      _condition.Points[row.Index] = point;
      row.Update(point);
      if (previousCategory != row.Category)
      {
         if (IsVisible(row))
         {
            UpdateRows(Points.Refresh);
            RaisePropertyChanged(nameof(SelectedPoint));
         }
         else SelectedGroup = Groups[0];
      }
      else
         foreach (var item in _rows) item.RefreshSetting();
      _changed();
   }

   [RelayCommand]
   private void MoveUp(EaPointRow? row) => MoveVisible(row, -1);

   [RelayCommand]
   private void MoveDown(EaPointRow? row) => MoveVisible(row, 1);

   private void MoveVisible(EaPointRow? row, int direction)
   {
      if (row is null) return;
      var visible = Points.Cast<EaPointRow>().ToList();
      var index = visible.IndexOf(row);
      var target = index + direction;
      if (index >= 0 && target >= 0 && target < visible.Count)
         Move(row, visible[target].Index);
   }

   internal void Move(EaPointRow row, int target)
   {
      var from = row.Index;
      if (_refreshing || from < 0 || target < 0 || target >= Count || from == target) return;
      UpdateRows(() =>
      {
         _condition.Points.Move(from, target);
         _rows.Move(from, target);
      });
      // 集合移动时保持当前详情和选择。
      RaisePropertyChanged(nameof(SelectedPoint));
      _changed();
   }

   [RelayCommand]
   private void DeletePoint(EaPointRow? row)
   {
      if (row is null || row.Index < 0 || RejectReferenced(row)) return;
      Growl.Ask(new GrowlInfo
      {
         Token = "HomePage",
         Message = LangService.Instance.Format("UiDelete0", row.Name),
         ConfirmStr = Text("CsvTemplateDelete"),
         CancelStr = Text("DbCancel"),
         ActionBeforeClose = confirmed =>
         {
            if (confirmed && _isCurrent() && row.Index >= 0 && !RejectReferenced(row)) Remove(row);
            return true;
         }
      });
   }

   private bool RejectReferenced(EaPointRow row)
   {
      var id = row.Model.PointId;
      var dependents = _condition.Points.Where(point => point.References(id)).Select(point => point.Name ?? "—").ToList();
      if (dependents.Count == 0) return false;
      Growl.Warning(new GrowlInfo
      {
         Token = "HomePage",
         Message = LangService.Instance.Format("EaPointReferenced", row.Name, string.Join(", ", dependents)),
         WaitTime = 4
      });
      return true;
   }

   private void Remove(EaPointRow row)
   {
      var index = row.Index;
      var visible = Points.Cast<EaPointRow>().ToList();
      var position = visible.IndexOf(row);
      var neighbor = position >= 0
         ? visible.ElementAtOrDefault(position + 1) ?? visible.ElementAtOrDefault(position - 1) : null;
      UpdateRows(() =>
      {
         _condition.Points.RemoveAt(index);
         _rows.RemoveAt(index);
      });
      if (SelectedPoint == row) SelectedPoint = neighbor;
      else Editor?.RefreshAfterRemoval(row.Model.Kind == EaPointKind.Po);
      RaisePropertyChanged(nameof(SelectedPoint));
      _changed();
   }

   private void UpdateRows(Action change)
   {
      _refreshing = true;
      try
      {
         change();
         RefreshRows();
      }
      finally { _refreshing = false; }
   }

   private void RefreshRows()
   {
      foreach (var group in Groups)
         group.Count = group.Category == EaPointCategory.All ? Count : _rows.Count(row => row.Category == group.Category);
      foreach (var row in _rows) row.RefreshOrderAndReferences();
      EaPointRow? previous = null;
      foreach (var row in Points.Cast<EaPointRow>())
      {
         row.CanMoveUp = previous is not null;
         row.CanMoveDown = false;
         if (previous is not null) previous.CanMoveDown = true;
         previous = row;
      }
      Editor?.RefreshIndex();
   }

   private static string Text(string key) => LangService.Instance.GetValue(key);
}
