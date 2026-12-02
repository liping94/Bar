using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using BarChip.Common.Models;
using Condition = BarChip.Common.Models.Conditions.Condition;

namespace BarChip.View.Services.Evaluation;

/// <summary>统一观察所有已声明来源；集合替换后自动重新订阅，释放时完整解绑。</summary>
public sealed class PointSourceObserver : IDisposable
{
    private readonly object _station;
    private readonly Action _changed;
    private readonly IReadOnlyList<PointSourceDefinition> _sources;
    private readonly HashSet<INotifyPropertyChanged> _objects = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<INotifyCollectionChanged> _collections = new(ReferenceEqualityComparer.Instance);
    private bool _handling;

    public PointSourceObserver(object station, Action changed)
    {
        _station = station; _changed = changed;
        _sources = PointSourceCatalogue.Describe(station.GetType());
        Observe();
    }

    private void Observe()
    {
        Detach();
        Add(_station);
        foreach (var source in _sources)
        {
            // 计算来源由工位属性通知，临时集合和点无需单独订阅。
            if (source.IsComputed) continue;
            // 观察共享的计量类别列表，添加或替换已登记的类别时重新绑定。
            if (source.MeteringType is not null && source.Property.GetValue(_station) is Condition metering)
            {
                Add(metering);
                AddCollection(metering.Items);
            }
            Add(source.Owner(_station));
            var items = source.Items(_station);
            AddCollection(items);
            if (items is not null) foreach (var point in items) Add(point);
        }
    }

    private void AddCollection(object? value)
    {
        if (value is INotifyCollectionChanged collection && _collections.Add(collection))
            CollectionChangedEventManager.AddHandler(collection, CollectionChanged);
    }

    private void Add(object? value)
    {
        if (value is INotifyPropertyChanged notify && _objects.Add(notify))
            PropertyChangedEventManager.AddHandler(notify, PropertyChanged, "");
    }

    private void PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (ReferenceEquals(sender, _station) && !string.IsNullOrEmpty(e.PropertyName)
            && _sources.All(s => s.Property.Name != e.PropertyName)) return;
        Refresh();
    }
    private void CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Refresh();
    private void Refresh()
    {
        if (_handling) return;
        _handling = true;
        try { Observe(); _changed(); }
        finally { _handling = false; }
    }
    private void Detach()
    {
        foreach (var value in _objects) PropertyChangedEventManager.RemoveHandler(value, PropertyChanged, "");
        foreach (var value in _collections) CollectionChangedEventManager.RemoveHandler(value, CollectionChanged);
        _objects.Clear(); _collections.Clear();
    }
    public void Dispose() => Detach();
}
