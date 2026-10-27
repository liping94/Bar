using System.IO;
using System.Text;
using FileOperation.Csv;

namespace BarChip.View.Services;

/// <summary>
/// 初始化 CsvTemplateStore 实例。
/// </summary>
/// <param name="storageKey">持久化文件的存储键。</param>
public sealed class CsvTemplateStore(string storageKey)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    /// <summary>
    /// 文件完整路径。
    /// </summary>
    public string FilePath { get; private set; } = Resolve(storageKey);
    /// <summary>
    /// 解析指定键对应的对象或路径。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <returns>指定键对应的对象或路径。</returns>
    private static string Resolve(string key) => Path.IsPathRooted(key) ? key : Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pss", "Storage", key);
    /// <summary>
    /// 切换模板存储所使用的型号文件路径。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task SetScopeAsync(string key)
    {
        await _gate.WaitAsync();
        try { FilePath = Resolve(key); }
        finally { _gate.Release(); }
    }
    /// <summary>
    /// 读取当前型号保存的 CSV 文件模板。
    /// </summary>
    /// <returns>异步返回已保存的 CSV 文件模板；文件不存在时为 null。</returns>
    public async Task<CsvDocumentTemplate?> LoadAsync()
    {
        await _gate.WaitAsync();
        try { return File.Exists(FilePath) ? CsvDocumentJson.Deserialize(await File.ReadAllTextAsync(FilePath)) : null; }
        finally { _gate.Release(); }
    }
    /// <summary>
    /// 校验模板并通过临时文件替换保存到当前型号。
    /// </summary>
    /// <param name="template">CSV 文件模板。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task SaveAsync(CsvDocumentTemplate template)
    {
        CsvExport.ValidateDocumentTemplate(template);
        var json = CsvDocumentJson.Serialize(template);
        await _gate.WaitAsync();
        var temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);
            await File.WriteAllTextAsync(temporary, json, new UTF8Encoding(false));
            File.Move(temporary, FilePath, true);
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            finally { _gate.Release(); }
        }
    }
}
