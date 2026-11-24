using System.Collections.Concurrent;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BarChip.View.Store;

/// <summary>测试计划的共享文件入口；各模块只替换自己的片段，避免保存时覆盖其它配置。</summary>
internal static class TestPlanFile
{
    internal const string Extension = ".plan.json";
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);

    internal static bool IsPlanPath(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>同一文件的读取和写入共用锁，确保读取到完整的计划。</summary>
    internal static async Task<JObject> ReadAsync(string path, CancellationToken cancellationToken = default)
    {
        path = Path.GetFullPath(path);
        var gate = Gates.GetOrAdd(path, _ => new(1, 1));
        await gate.WaitAsync(cancellationToken);
        try { return await ReadUnlockedAsync(path, cancellationToken); }
        finally { gate.Release(); }
    }

    /// <summary>创建或整体写入计划；新建时禁止覆盖同名文件。</summary>
    internal static async Task WriteAsync(string path, JObject document, bool overwrite = true)
    {
        path = Path.GetFullPath(path);
        var gate = Gates.GetOrAdd(path, _ => new(1, 1));
        await gate.WaitAsync();
        try { await WriteUnlockedAsync(path, document, overwrite); }
        finally { gate.Release(); }
    }

    /// <summary>在同一个锁内读取、修改片段并原子保存，保留其它模块刚保存的内容。</summary>
    internal static async Task UpdateAsync(string path, Action<JObject> update)
    {
        path = Path.GetFullPath(path);
        var gate = Gates.GetOrAdd(path, _ => new(1, 1));
        await gate.WaitAsync();
        try
        {
            var document = await ReadUnlockedAsync(path, CancellationToken.None);
            update(document);
            await WriteUnlockedAsync(path, document, true);
        }
        finally { gate.Release(); }
    }

    private static async Task<JObject> ReadUnlockedAsync(string path, CancellationToken cancellationToken)
    {
        var document = JObject.Parse(await File.ReadAllTextAsync(path, cancellationToken));
        Validate(document);
        return document;
    }

    private static void Validate(JObject document)
    {
        if (document["Version"]?.Type != JTokenType.Integer || document.Value<int>("Version") != 1)
            throw new InvalidDataException("测试计划文件版本无效。");
    }

    private static async Task WriteUnlockedAsync(string path, JObject document, bool overwrite)
    {
        Validate(document);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, document.ToString(Formatting.Indented), new UTF8Encoding(false));
            File.Move(temporary, path, overwrite);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
