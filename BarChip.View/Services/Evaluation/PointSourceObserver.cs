using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;

namespace BarChip.View.Services.Evaluation;

/// <summary>统一观察已注册的测点来源；集合或来源属性替换后自动重新订阅，释放时完整解绑。</summary>
public sealed class PointSourceObserver : IDisposable
{
    private readonly StationTestSettings _station;
    private readonly Action _changed;
    private readonly HashSet<string> _stationProperties;
    private readonly HashSet<INotifyPropertyChanged> _objects = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<INotifyCollectionChanged> _collections = new(ReferenceEqualityComparer.Instance);
    private bool _handling;

    public PointSourceObserver(StationTestSettings station, Action changed)
    {
        _station = station ?? throw new ArgumentNullException(nameof(station));
        _changed = changed ?? throw new ArgumentNullException(nameof(changed));
        _stationProperties = PointSourceCatalogue.Sources
            .Select(source => source.SourcePropertyName)
            .OfType<string>()
            .Concat([nameof(StationTestSettings.LivConditions)])
            .ToHashSet(StringComparer.Ordinal);
        Observe();
    }

    private void Observe()
    {
        Detach();
        Add(_station);
        foreach (var source in PointSourceCatalogue.Sources)
            source.Observe(_station, Add, AddCollection);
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
            && !_stationProperties.Contains(e.PropertyName)) return;
        if (sender is LivCondition && !string.IsNullOrEmpty(e.PropertyName)
            && e.PropertyName is not (nameof(LivCondition.Metering) or nameof(LivCondition.Name) or nameof(LivCondition.PointId))) return;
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
        _objects.Clear();
        _collections.Clear();
    }

    public void Dispose() => Detach();
}
