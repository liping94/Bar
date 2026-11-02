using BarChip.View.Models.Database;

namespace BarChip.View.ViewModels.Database;

/// <summary>数据库表单字段；使用资源键支持页面实时切换语言。</summary>
public class DatabaseParameterViewModel : Share.Localization.LocalizedObservableValidator
{
    private readonly Action<DatabaseParameterViewModel> _changed;
    private string _value;
    /// <summary>建立可绑定的文本、密码或选项字段。</summary>
    public DatabaseParameterViewModel(string key, string labelKey, string value, bool wide, bool secret,
        IReadOnlyList<DatabaseParameterOption>? options, Action<DatabaseParameterViewModel> changed)
    { Key = key; LabelKey = labelKey; _value = value; IsWide = wide; IsSecret = secret; Options = options; _changed = changed; }
    public string Key { get; }
    public string LabelKey { get; }
    public bool IsWide { get; }
    public bool IsSecret { get; }
    public virtual bool IsRequired => false;
    public bool IsChoice => Options is not null;
    public IReadOnlyList<DatabaseParameterOption>? Options { get; }
    public virtual string Value { get => _value; set { if (SetProperty(ref _value, value ?? "", true)) _changed(this); } }
    public void Validate() => ValidateAllProperties();
}
