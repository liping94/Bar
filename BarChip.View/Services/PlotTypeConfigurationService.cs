using System.IO;
using BarChip.View.Models;
using FileOperation;

namespace BarChip.View.Services;

/// <summary>由应用配置根持有的一份公共类型库。对调用方只发布独立快照。</summary>
public sealed class PlotTypeConfigurationService(string storageKey)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private PlotTypeDefinition[] _types = [];
    private Dictionary<string, string> _usageBindings = new();
    public long BindingsRevision { get; private set; }
    private bool _loaded;
    public event EventHandler<PlotTypeChangedEventArgs>? Changed;
    public IReadOnlyList<PlotTypeDefinition> GetAll() => _types.Select(t => t.Snapshot()).ToArray();
    public PlotTypeDefinition? Find(string id) => _types.FirstOrDefault(t => t.ConfigId == id)?.Snapshot();
    // 兼容已有同名类型；显式选择基础样式用空字符串保存。
    public string ResolveUsage(string key) => _usageBindings.GetValueOrDefault(key, key);
    public PlotTypeLibrary Snapshot() => new() { Types = GetAll().ToArray(), UsageBindings = new(_usageBindings), BindingsRevision = BindingsRevision };
    public async Task InitializeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_loaded) return;
            var library = await LocalStorage.Instance.GetAsync<PlotTypeLibrary>(storageKey);
            // LocalStorage 对损坏 JSON 返回 null；已有文件不能因此被默认模板覆盖。
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pss", "Storage", storageKey);
            if (library is null && File.Exists(path))
                throw new InvalidDataException("曲线类型配置文件无法读取，请修复文件后重新加载。");
            if (library is not null)
            {
                if (library.Version != 1 || library.Types is null || library.Types.Length > 100 || library.Types.Any(t => PlotConfigurationRules.Validate(t) is not null || t.Revision < 1) || library.Types.Select(t => t.ConfigId).Distinct(StringComparer.OrdinalIgnoreCase).Count() != library.Types.Length)
                    throw new InvalidDataException("曲线类型配置文件无效，请检查文件后重试。");
                if (library.UsageBindings is null || library.BindingsRevision < 0 || ValidateBindings(library.UsageBindings, library.Types) is not null)
                    throw new InvalidDataException("图表应用关系无效，请检查对应的曲线类型与数据键。");
                _types = library.Types.Select(t => t.Snapshot()).ToArray();
                _usageBindings = new(library.UsageBindings); BindingsRevision = library.BindingsRevision;
            }
            _loaded = true;
        }
        finally { _gate.Release(); }
    }
    public async Task<PlotTypeDefinition> SaveAsync(PlotTypeDefinition draft)
    {
        if (PlotConfigurationRules.Validate(draft) is { } error) throw new ArgumentException(error);
        var snapshot = draft.Snapshot();
        await InitializeAsync();
        await _gate.WaitAsync();
        PlotTypeDefinition saved;
        try
        {
            var previous = _types.FirstOrDefault(t => string.Equals(t.ConfigId, snapshot.ConfigId, StringComparison.OrdinalIgnoreCase));
            if ((previous?.Revision ?? 0) != snapshot.Revision || (previous is not null && previous.ConfigId != snapshot.ConfigId)) throw new InvalidOperationException("此类型已被修改，请重新加载已保存配置后再编辑。");
            if (previous is null && _types.Length >= 100) throw new InvalidOperationException("最多支持 100 个曲线类型。");
            saved = snapshot with { Revision = snapshot.Revision + 1 };
            var next = previous is null ? _types.Append(saved).ToArray() : _types.Select(t => t.ConfigId == saved.ConfigId ? saved : t).ToArray();
            if (ValidateBindings(_usageBindings, next) is { } bindingError) throw new ArgumentException(bindingError);
            if (!await LocalStorage.Instance.WriteAsync(storageKey, new PlotTypeLibrary { Types = next, UsageBindings = new(_usageBindings), BindingsRevision = BindingsRevision })) throw new IOException("保存失败，原有生效配置保持不变。请检查文件是否被占用。");
            _types = next;
        }
        finally { _gate.Release(); }
        Notify(new(saved.ConfigId, saved.Revision));
        return saved.Snapshot();
    }

    public async Task SaveUsageBindingsAsync(IReadOnlyDictionary<string, string> bindings, long expectedRevision)
    {
        var next = bindings.ToDictionary(p => p.Key, p => p.Value);
        await InitializeAsync(); await _gate.WaitAsync();
        try
        {
            if (BindingsRevision != expectedRevision) throw new InvalidOperationException("图表应用关系已被修改，请重新打开后再保存。");
            if (ValidateBindings(next, _types) is { } error) throw new ArgumentException(error);
            var revision = BindingsRevision + 1;
            if (!await LocalStorage.Instance.WriteAsync(storageKey, new PlotTypeLibrary { Types = GetAll().ToArray(), UsageBindings = next, BindingsRevision = revision }))
                throw new IOException("保存应用关系失败，原有关系保持不变。");
            _usageBindings = next; BindingsRevision = revision;
        }
        finally { _gate.Release(); }
        Notify(new("", BindingsRevision, true));
    }

    public static string? ValidateBindings(IReadOnlyDictionary<string, string> bindings, IReadOnlyList<PlotTypeDefinition> types)
    {
        foreach (var (key, id) in bindings)
        {
            var usage = PlotUsage.All.FirstOrDefault(u => u.Key == key);
            if (usage is null || id is null) return "未知的图表应用场景。";
            if (id.Length == 0) continue;
            var type = types.FirstOrDefault(t => t.ConfigId == id);
            if (type is null) return $"{usage.Name} 引用的类型 {id} 尚未保存。";
            var visible = type.Series.Where(s => s.Visible).ToArray();
            if (visible.Length == 0) return $"{usage.Name}：{type.Name} 至少需要一条可见的 Series。";
            var unknown = visible.Select(s => s.SourceKey).Except(usage.Sources).ToArray();
            if (unknown.Length > 0) return $"{usage.Name} 无法提供 {string.Join("、", unknown)}；请在类型中使用 {string.Join(" / ", usage.Sources)} 数据键。";
        }
        return null;
    }

    private void Notify(PlotTypeChangedEventArgs args)
    {
        // 持久化成功后，单个视图通知失败不能把已提交的保存报告为失败。
        foreach (EventHandler<PlotTypeChangedEventArgs> handler in Changed?.GetInvocationList() ?? Array.Empty<Delegate>())
        {
            try { handler(this, args); }
            catch (Exception ex) { System.Diagnostics.Trace.TraceError("曲线配置更新通知失败：{0}", ex); }
        }
    }
}

public sealed class PlotTypeChangedEventArgs(string configId, long revision, bool bindingsChanged = false) : EventArgs
{
    public string ConfigId { get; } = configId;
    public long Revision { get; } = revision;
    public bool BindingsChanged { get; } = bindingsChanged;
}
