using System.Reflection;
using System.Windows;
using BarChip.Language;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BarChip.Share.Localization;

/// <summary>验证模型的语言刷新；只重算已有错误，不写入输入字段。</summary>
public abstract class LocalizedObservableValidator : ObservableValidator
{
    protected LocalizedObservableValidator() =>
        WeakEventManager<LangService, EventArgs>.AddHandler(LangService.Instance, nameof(LangService.LanguageChanged), LanguageChanged);

    private void LanguageChanged(object? sender, EventArgs e)
    {
        foreach (var property in GetType().GetProperties().Where(p => p.GetCustomAttribute<LocalizedPropertyAttribute>() is not null))
            OnPropertyChanged(property.Name);
        if (HasErrors) ValidateAllProperties();
    }
}
