using Prism.Mvvm;

namespace BarChip.View.ViewModels.Operation;

/// <summary>工位总览内一排图表，按流程顺序列出节点并独立记住所选节点。</summary>
public sealed class OperationChartLaneViewModel : BindableBase
{
   private OperationChartGroupViewModel? _selectedGroup;

   public IReadOnlyList<OperationChartGroupViewModel> Groups { get; private set; } = Array.Empty<OperationChartGroupViewModel>();
   public bool HasMultipleGroups => Groups.Count > 1;
   public OperationChartGroupViewModel? SelectedGroup
   {
      get => _selectedGroup;
      set
      {
         if (value is not null && Groups.Contains(value)) SetProperty(ref _selectedGroup, value);
      }
   }

   internal void UpdateGroups(IReadOnlyList<OperationChartGroupViewModel> groups)
   {
      if (Groups.SequenceEqual(groups)) return;
      _selectedGroup = groups.FirstOrDefault(group => group.NodeId == _selectedGroup?.NodeId) ?? groups.FirstOrDefault();
      Groups = groups;
      RaisePropertyChanged(nameof(Groups));
      RaisePropertyChanged(nameof(HasMultipleGroups));
      RaisePropertyChanged(nameof(SelectedGroup));
   }
}
