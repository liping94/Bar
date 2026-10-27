using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;

namespace BarChip.Share.Resources;

/// <summary>
/// 按界面调度器共享资源字典实例，并解析显式声明的样式依赖。
/// </summary>
public sealed class SharedResourceDictionary : ResourceDictionary
{
    private static readonly ConditionalWeakTable<Dispatcher, Dictionary<Uri, ResourceDictionary>> Cache = new();
    private Uri? _source;

    /// <summary>
    /// 数据来源。
    /// </summary>
    public new Uri? Source
    {
        get => _source;
        set
        {
            if (value is null) throw new ArgumentNullException(nameof(value));
            if (Equals(_source, value)) return;
            var dispatcher = Dispatcher.CurrentDispatcher;
            dispatcher.VerifyAccess();
            var dictionaries = Cache.GetValue(dispatcher, _ => new Dictionary<Uri, ResourceDictionary>());
            if (!dictionaries.TryGetValue(value, out var dictionary))
            {
                dictionary = new ResourceDictionary { Source = value };
                dictionaries.Add(value, dictionary);
            }
            MergedDictionaries.Clear();
            MergedDictionaries.Add(dictionary);
            _source = value;
        }
    }
}
