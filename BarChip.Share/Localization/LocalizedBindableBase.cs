using System.Collections.Concurrent;
using System.Reflection;
using System.Windows;
using BarChip.Language;
using Prism.Mvvm;

namespace BarChip.Share.Localization;

/// <summary>只通知标记过的显示属性，避免切换语言触发参数编辑或草稿变脏。</summary>
public abstract class LocalizedBindableBase : BindableBase
{
    private static readonly ConcurrentDictionary<Type, string[]> Properties = new();

    protected LocalizedBindableBase()
    {
        if (LanguageProperties(GetType()).Length > 0)
            WeakEventManager<LangService, EventArgs>.AddHandler(LangService.Instance, nameof(LangService.LanguageChanged), OnLanguageChanged);
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        foreach (var name in LanguageProperties(GetType()))
            RaisePropertyChanged(name);
    }

    private static string[] LanguageProperties(Type type) => Properties.GetOrAdd(type, t => t.GetProperties()
        .Where(p => p.GetCustomAttribute<LocalizedPropertyAttribute>() is not null)
        .Select(p => p.Name).ToArray());
}
