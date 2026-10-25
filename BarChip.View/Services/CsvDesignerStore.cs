using System.IO;
using System.Text;
using BarChip.View.Models;
using FileOperation.Csv;
using Newtonsoft.Json;

namespace BarChip.View.Services;

/// <summary>编辑器状态独立于生产参数；导出文件始终只包含 CsvProfile。</summary>
public sealed class CsvDesignerStore(string storageKey)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    public string FilePath { get; private set; } = Path.IsPathRooted(storageKey) ? storageKey : Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pss", "Storage", storageKey);

    public async Task SetScopeAsync(string storageKey)
    {
        await _gate.WaitAsync();
        try
        {
            FilePath = Path.IsPathRooted(storageKey) ? storageKey : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pss", "Storage", storageKey);
        }
        finally { _gate.Release(); }
    }

    public async Task<CsvDesignerState?> LoadAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (!File.Exists(FilePath)) return null;
            var state = JsonConvert.DeserializeObject<CsvDesignerState>(await File.ReadAllTextAsync(FilePath), SafeJson)
                ?? throw new InvalidDataException("CSV 配置文件为空。");
            Validate(state);
            return state;
        }
        finally { _gate.Release(); }
    }

    public async Task SaveAsync(CsvDesignerState state)
    {
        Validate(state);
        var json = JsonConvert.SerializeObject(state, Formatting.Indented, SafeJson);
        await _gate.WaitAsync();
        var temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);
            await File.WriteAllTextAsync(temporary, json, new UTF8Encoding(false));
            File.Move(temporary, FilePath, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); _gate.Release(); }
    }

    public static void Validate(CsvDesignerState state)
    {
        if (state.Version != 1 || state.Profile is null || state.HeaderConditions is null)
            throw new InvalidDataException("CSV 编辑器配置无效或版本不支持。");
        if (state.ResultCount is < 0 or > 20) throw new InvalidDataException("预览测试次数必须为 0–20。");
        if (state.Profile.Items?.Count > 100) throw new InvalidDataException("编辑器最多支持 100 个字段。");
        new CsvExport().PreviewHeaders(state.Profile, state.IsAggregate ? state.ResultCount : null, state.HeaderConditions);
    }

    public static readonly JsonSerializerSettings SafeJson = new() { TypeNameHandling = TypeNameHandling.None, MaxDepth = 32 };
}
