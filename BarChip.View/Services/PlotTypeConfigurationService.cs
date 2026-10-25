using System.IO;
using BarChip.View.Models;
using FileOperation;

namespace BarChip.View.Services;

/// <summary>Owns the shared, versioned library of user-configured plot types.</summary>
public sealed class PlotTypeConfigurationService(string storageKey)
{
    private const int CurrentVersion = 3;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private PlotTypeDefinition[] _types = [];
    private bool _loaded;
    private string _storageKey = storageKey;

    public BarChip.Flow.ActionCatalog ActionCatalog { get; set; } = new(typeof(PlotTypeConfigurationService).Assembly, typeof(BarChip.Flow.OperationRunData).Assembly);
    public event EventHandler<PlotTypeChangedEventArgs>? Changed;
    public IReadOnlyList<PlotTypeDefinition> GetAll() => _types.Select(type => type.Snapshot()).ToArray();
    public PlotTypeDefinition? Find(string id) => _types.FirstOrDefault(type => type.ConfigId == id)?.Snapshot();
    public PlotTypeDefinition? FindForAction(string actionId)
        => _types.FirstOrDefault(type => type.ActionIds.Contains(actionId, StringComparer.Ordinal))?.Snapshot();
    public PlotTypeLibrary Snapshot() => new() { Version = CurrentVersion, Types = GetAll().ToArray() };

    public async Task InitializeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_loaded) return;
            var document = await LocalStorage.Instance.GetAsync<Newtonsoft.Json.Linq.JObject>(_storageKey);
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pss", "Storage", _storageKey);
            if (document is null && File.Exists(path))
                throw new InvalidDataException("曲线类型配置文件无法读取，请修复文件后重新加载。");

            var version = document?["Version"]?.Type == Newtonsoft.Json.Linq.JTokenType.Integer ? (int?)document["Version"] : null;
            if (document is null)
            {
                _types = [];
            }
            else if (version is 1 or 2)
            {
                var empty = new PlotTypeLibrary { Version = CurrentVersion, Types = [] };
                if (!await LocalStorage.Instance.WriteAsync(_storageKey, empty))
                    throw new IOException("无法初始化空曲线类型库，请检查配置文件是否被占用。");
                _types = [];
            }
            else
            {
                if (version != CurrentVersion)
                    throw new InvalidDataException("曲线类型配置库版本无效，请检查文件后重试。");
                var library = document.ToObject<PlotTypeLibrary>()!;
                if (ValidateLibrary(library, requireSavedRevision: true) is { } error)
                    throw new InvalidDataException(error);
                _types = library.Types.Select(type => type.Snapshot()).ToArray();
            }
            _loaded = true;
        }
        finally { _gate.Release(); }
    }

    /// <summary>Apply a validated model library while preserving the service instance bound by existing views.</summary>
    public async Task SetScopeAsync(string key, PlotTypeConfigurationService prepared, bool notify = true)
    {
        await prepared.InitializeAsync();
        await _gate.WaitAsync();
        try
        {
            _storageKey = key;
            _types = prepared.GetAll().Select(type => type.Snapshot()).ToArray();
            _loaded = true;
        }
        finally { _gate.Release(); }
        if (notify) Notify(new("", 0, true));
    }

    public void NotifyScopeChanged() => Notify(new("", 0, true));

    public async Task<PlotTypeDefinition> SaveAsync(PlotTypeDefinition draft)
    {
        if (PlotConfigurationRules.Validate(draft) is { } error) throw new ArgumentException(error);
        var snapshot = draft.Snapshot();
        await InitializeAsync();
        await _gate.WaitAsync();
        PlotTypeDefinition saved;
        try
        {
            var previous = _types.FirstOrDefault(type => string.Equals(type.ConfigId, snapshot.ConfigId, StringComparison.OrdinalIgnoreCase));
            if ((previous?.Revision ?? 0) != snapshot.Revision || (previous is not null && previous.ConfigId != snapshot.ConfigId))
                throw new InvalidOperationException("此类型已被修改，请重新加载已保存配置后再编辑。");
            if (previous is null && _types.Length >= 100) throw new InvalidOperationException("最多支持 100 个曲线类型。");
            saved = snapshot with { Revision = snapshot.Revision + 1 };
            var next = previous is null ? _types.Append(saved).ToArray() : _types.Select(type => type.ConfigId == saved.ConfigId ? saved : type).ToArray();
            if (PlotConfigurationRules.ValidateChartBindings(next) is { } bindingError) throw new ArgumentException(bindingError);
            await WriteAsync(next, "保存失败，原有生效配置保持不变。请检查文件是否被占用。");
            _types = next;
        }
        finally { _gate.Release(); }
        Notify(new(saved.ConfigId, saved.Revision));
        return saved.Snapshot();
    }

    public async Task ImportAsync(PlotTypeLibrary library)
    {
        if (library is null || library.Version != CurrentVersion)
            throw new ArgumentException("仅支持导入 Version 3 曲线配置库。");
        if (ValidateLibrary(library, requireSavedRevision: true) is { } error)
            throw new ArgumentException(error);
        library = library with { Types = library.Types.Select(type => type.Snapshot()).ToArray() };
        await InitializeAsync();
        await _gate.WaitAsync();
        try
        {
            var next = _types.ToList();
            foreach (var type in library.Types)
            {
                if (next.Any(existing => existing.ConfigId.Equals(type.ConfigId, StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException($"配置 ID {type.ConfigId} 已存在，导入已取消。");
                next.Add(type with { Revision = 1 });
            }
            if (next.Count > 100) throw new ArgumentException("最多支持 100 个曲线类型。");
            if (PlotConfigurationRules.ValidateChartBindings(next) is { } bindingError) throw new ArgumentException(bindingError);
            await WriteAsync(next.ToArray(), "导入保存失败，原配置保持不变。");
            _types = next.ToArray();
        }
        finally { _gate.Release(); }
        Notify(new("", 0, true));
    }

    private static string? ValidateLibrary(PlotTypeLibrary library, bool requireSavedRevision)
    {
        if (library.Types is null || library.Types.Length > 100) return "曲线类型数量无效。";
        if (library.Types.Any(type => type is null || PlotConfigurationRules.Validate(type) is not null
            || (requireSavedRevision ? type.Revision < 1 : type.Revision < 0))) return "曲线类型配置无效。";
        if (library.Types.Select(type => type.ConfigId).Distinct(StringComparer.OrdinalIgnoreCase).Count() != library.Types.Length)
            return "配置 ID 重复。";
        return PlotConfigurationRules.ValidateChartBindings(library.Types);
    }

    private async Task WriteAsync(PlotTypeDefinition[] types, string failureMessage)
    {
        var library = new PlotTypeLibrary { Version = CurrentVersion, Types = types.Select(type => type.Snapshot()).ToArray() };
        if (!await LocalStorage.Instance.WriteAsync(_storageKey, library)) throw new IOException(failureMessage);
    }

    private void Notify(PlotTypeChangedEventArgs args)
    {
        foreach (EventHandler<PlotTypeChangedEventArgs> handler in Changed?.GetInvocationList() ?? Array.Empty<Delegate>())
        {
            try { handler(this, args); }
            catch (Exception ex) { System.Diagnostics.Trace.TraceError("曲线配置更新通知失败：{0}", ex); }
        }
    }
}

public sealed class PlotTypeChangedEventArgs(string configId, long revision, bool allTypesChanged = false) : EventArgs
{
    public string ConfigId { get; } = configId;
    public long Revision { get; } = revision;
    public bool AllTypesChanged { get; } = allTypesChanged;
}
