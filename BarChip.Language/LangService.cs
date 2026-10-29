using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;

namespace BarChip.Language;

/// <summary>统一加载 XAML 语言字典；界面使用 DynamicResource，动态消息按键读取。</summary>
public sealed class LangService : INotifyPropertyChanged
{
    private static readonly Lazy<LangService> Lazy = new(() => new LangService());
    public static LangService Instance => Lazy.Value;
    private IReadOnlyDictionary<string, string> _values = new Dictionary<string, string>();
    private readonly Dictionary<string, string> _displayKeys = new(StringComparer.Ordinal);
    private ResourceDictionary? _dictionary;
    private MessagePattern[] _messagePatterns = Array.Empty<MessagePattern>();

    public string CurrentLanguage { get; private set; } = "zh-CN";
    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler<EventArgs>? LanguageChanged;

    public void AutoSetLanguage() => SwitchLang(CultureInfo.CurrentUICulture.Name);

    /// <summary>只返回程序集实际提供的语言，不把其他系统区域直接拼成资源路径。</summary>
    public static IEnumerable<string> GetAvailableLanguages(string preFix = "Languages/")
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream($"{assembly.GetName().Name}.g.resources");
        if (stream is null) yield break;
        using var reader = new ResourceReader(stream);
        foreach (DictionaryEntry entry in reader)
        {
            var path = entry.Key.ToString();
            if (path?.StartsWith(preFix, StringComparison.OrdinalIgnoreCase) == true && path.EndsWith(".baml", StringComparison.OrdinalIgnoreCase))
                yield return CultureInfo.GetCultureInfo(path[preFix.Length..^5]).Name;
        }
    }

    public void SwitchLang(string? langCode)
    {
        var app = Application.Current;
        if (app is not null && !app.Dispatcher.CheckAccess())
        {
            app.Dispatcher.Invoke(() => SwitchLang(langCode));
            return;
        }
        // 中文区域共用简体资源，其余区域回落到英文；不修改数值存储使用的区域规则。
        var code = langCode?.StartsWith("zh", StringComparison.OrdinalIgnoreCase) == true ? "zh-CN" : "en-US";
        if (_dictionary is not null && CurrentLanguage == code) return;
        var dictionary = Load(code);
        var values = Read(dictionary);
        if (_displayKeys.Count == 0)
        {
            var patterns = new List<MessagePattern>();
            foreach (var language in new[] { "zh-CN", "en-US" })
                foreach (var pair in Read(Load(language)))
                {
                    _displayKeys.TryAdd(pair.Value, pair.Key);
                    if (CreatePattern(language, pair.Key, pair.Value) is { } pattern) patterns.Add(pattern);
                }
            _messagePatterns = patterns.OrderByDescending(p => p.LiteralLength).ToArray();
        }
        // 先构造完整快照，再替换资源，避免后台任务读取到切换一半的字典。
        _values = values;
        CurrentLanguage = code;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture;
        if (app is not null)
        {
            var dictionaries = app.Resources.MergedDictionaries;
            var old = dictionaries.Where(d => d.Source?.OriginalString.Contains("BarChip.Language;component/Languages/", StringComparison.OrdinalIgnoreCase) == true).ToArray();
            dictionaries.Add(dictionary);
            foreach (var item in old) dictionaries.Remove(item);
        }
        _dictionary = dictionary;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentLanguage)));
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    public string GetValue(string key)
    {
        if (_values.TryGetValue(key, out var value)) return value;
        // 支持独立设计器预览；缺键显示键名，便于发现遗漏。
        if (Application.Current?.Dispatcher.CheckAccess() == true && Application.Current.TryFindResource(key) is string text) return text;
        return key;
    }

    public string Format(string key, params object?[] arguments) => string.Format(CultureInfo.CurrentCulture, GetValue(key), arguments);

    /// <summary>仅用于固定选项和元数据标题。用户名称、设备 Key、输入内容不要调用此方法。</summary>
    public string TranslateDisplay(string? text)
    {
        if (text is null) return "";
        if (_values.TryGetValue(text, out var resource)) return resource;
        return _displayKeys.TryGetValue(text, out var key) ? GetValue(key) : text;
    }

    /// <summary>指标目录使用“用户点位 · 指标 / 单位”，只翻译最后的指标名。</summary>
    public string TranslateMetric(string? text)
    {
        if (text is null) return "";
        var pointEnd = text.LastIndexOf(" · ", StringComparison.Ordinal);
        var prefix = pointEnd < 0 ? "" : text[..(pointEnd + 3)];
        var metric = pointEnd < 0 ? text : text[(pointEnd + 3)..];
        var unitStart = metric.LastIndexOf(" / ", StringComparison.Ordinal);
        return prefix + (unitStart < 0 ? TranslateDisplay(metric)
            : TranslateDisplay(metric[..unitStart]) + metric[unitStart..]);
    }

    /// <summary>
    /// 业务库不依赖 WPF；在消息显示边界匹配完整资源模板，保留占位参数原文。
    /// 不做子串替换，不把用户输入、设备命令或存储值交给此方法。
    /// </summary>
    public string TranslateMessage(string? text)
    {
        var translated = TranslateDisplay(text);
        if (text is null || translated != text || text.Length > 4096) return translated;
        foreach (var pattern in _messagePatterns)
        {
            if (pattern.Language == CurrentLanguage) continue;
            try
            {
                var match = pattern.Expression.Match(text);
                if (match.Success)
                    return Format(pattern.Key, Enumerable.Range(0, pattern.Count)
                        .Select(i => (object?)match.Groups["p" + i].Value).ToArray());
            }
            catch (RegexMatchTimeoutException) { /* 外部异常内容过长或异常时保留原文。 */ }
        }
        return text;
    }

    private sealed record MessagePattern(string Language, string Key, Regex Expression, int Count, int LiteralLength);

    private static MessagePattern? CreatePattern(string language, string key, string format)
    {
        var placeholders = Regex.Matches(format, @"\{(\d+)(?:,-?\d+)?(?::[^{}]+)?\}");
        if (placeholders.Count == 0) return null;
        var expression = new StringBuilder(@"\A");
        var seen = new HashSet<int>();
        var offset = 0;
        var literalLength = 0;
        foreach (Match placeholder in placeholders)
        {
            var literal = format[offset..placeholder.Index];
            literalLength += literal.Length;
            expression.Append(Regex.Escape(literal));
            var index = int.Parse(placeholder.Groups[1].Value, CultureInfo.InvariantCulture);
            expression.Append(seen.Add(index) ? $"(?<p{index}>.*?)" : $@"\k<p{index}>");
            offset = placeholder.Index + placeholder.Length;
        }
        literalLength += format.Length - offset;
        if (literalLength < 2) return null;
        expression.Append(Regex.Escape(format[offset..])).Append(@"\z");
        return new(language, key, new Regex(expression.ToString(), RegexOptions.Singleline | RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(20)), seen.Max() + 1, literalLength);
    }

    private static ResourceDictionary Load(string code) => new()
    {
        Source = new Uri($"/BarChip.Language;component/Languages/{code}.xaml", UriKind.Relative)
    };
    private static Dictionary<string, string> Read(ResourceDictionary dictionary) => dictionary.Keys.Cast<object>()
        .Where(key => key is string && dictionary[key] is string)
        .ToDictionary(key => (string)key, key => (string)dictionary[key], StringComparer.Ordinal);
}
