using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace BarChip.View.ViewModels;

/// <summary>
/// 发布准备完成的数据，一次通知刷新，避免初始化时逐项触发布局。
/// </summary>
public sealed class OperationCollection<T> : ObservableCollection<T>
{
   /// <summary>
   /// 以新的结果集合替换当前内容。
   /// </summary>
   /// <param name="items">条目集合。</param>
   public void Replace(IEnumerable<T> items)
   {
      CheckReentrancy();
      Items.Clear();
      foreach (var item in items) Items.Add(item);
      OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
      OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
      OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
   }
}
