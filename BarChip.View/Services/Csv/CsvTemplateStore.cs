using Newtonsoft.Json.Linq;
using BarChip.View.Models;
using BarChip.View.Store;
using System.IO;
using System.Text;
using FileOperation.Csv;

namespace BarChip.View.Services.Csv;

/// <summary>
/// 初始化 CsvTemplateStore 实例。
/// </summary>
/// <param name="storageKey">持久化文件的存储键。</param>
public sealed class CsvTemplateStore(string storageKey) : BarChip.Flow.Export.ICsvTemplateProvider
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
    public async Task<CsvDocumentTemplate?> LoadAsync(CancellationToken cancellationToken = default)
    {
        var stored = await LoadSavedAsync(cancellationToken);
        if (stored is null) return null;
        var definition = CsvTemplateDefinition.Parse(stored.Designer
            ?? throw new InvalidDataException(Language.LangService.Instance.GetValue("UiTemplateIsMissingMeasurementCollectionDefinitionsConfigureItAgain")));
        // 正式导出重新解析当前属性路径，并拒绝失效指标。
        return definition.Compile();
    }
    /// <summary>编辑页只使用当前定义。删除旧格式配置后创建新草稿，不转换旧字段。</summary>
    internal async Task<(CsvTemplateDefinition Definition, bool IsSaved)> LoadForEditingAsync(CsvTemplateCatalog catalog)
    {
        await _gate.WaitAsync();
        try
        {
            if (!File.Exists(FilePath)) return (CsvTemplateDefinition.Create(catalog), false);
            var document = await ReadTemplateDocumentAsync();
            if (document is null) return (CsvTemplateDefinition.Create(catalog), false);
            if (!IsCurrentDocument(document))
            {
                // 更新时重新检查版本，避免覆盖刚在另一处保存的新模板。
                if (TestPlanFile.IsPlanPath(FilePath))
                {
                    await ClearObsoletePlanTemplateAsync(FilePath);
                    document = await ReadTemplateDocumentAsync();
                }
                else
                {
                    File.Delete(FilePath);
                    document = null;
                }
            }
            return document is null ? (CsvTemplateDefinition.Create(catalog), false)
                : (CsvTemplateDefinition.Parse((JObject)document.GetValue("Designer", StringComparison.OrdinalIgnoreCase)!), true);
        }
        finally { _gate.Release(); }
    }

    /// <summary>启动和型号复制只读取持久化结构，不检查当前模型的指标或重建输出列。</summary>
    internal async Task<CsvDocumentTemplate?> LoadSavedAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(FilePath)) return null;
            var document = await ReadTemplateDocumentAsync(cancellationToken);
            return IsCurrentDocument(document) ? CsvDocumentJson.Deserialize(document!.ToString()) : null;
        }
        finally { _gate.Release(); }
    }
    /// <summary>
    /// 校验模板并通过临时文件替换保存到当前型号。
    /// </summary>
    /// <param name="template">CSV 文件模板。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task SaveAsync(CsvDocumentTemplate template)
    {
        template = CsvTemplateDefinition.Parse(template.Designer
            ?? throw new InvalidDataException(Language.LangService.Instance.GetValue("UiTemplateMustContainMeasurementCollectionDefinitions"))).Compile();
        await WriteAsync(template);
    }
    internal static bool IsCurrentDocument(JObject? template) =>
        template?.GetValue("Designer", StringComparison.OrdinalIgnoreCase) is JObject designer
        && CsvTemplateDefinition.IsCurrent(designer);

    internal static Task ClearObsoletePlanTemplateAsync(string path) => TestPlanFile.UpdateAsync(path, plan =>
    {
        if (plan["CsvTemplate"] is JObject previous && !IsCurrentDocument(previous))
            plan["CsvTemplate"] = JValue.CreateNull();
    });
    private async Task WriteAsync(CsvDocumentTemplate template)
    {
        CsvExport.ValidateDocumentTemplate(template);
        var json = CsvDocumentJson.Serialize(template);
        await _gate.WaitAsync();
        var temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if (TestPlanFile.IsPlanPath(FilePath))
            {
                // 沿用模板专用序列化，只将结果写入计划里的 CSV 片段。
                await TestPlanFile.UpdateAsync(FilePath, plan => plan["CsvTemplate"] = JObject.Parse(json));
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);
            await File.WriteAllTextAsync(temporary, json, new UTF8Encoding(false));
            // 保留被替换的用户配置；备份与替换一起完成，备份失败时不覆盖原文件。
            if (File.Exists(FilePath))
            {
                var backup = FilePath + ".backup-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + "-" + Guid.NewGuid().ToString("N");
                File.Replace(temporary, FilePath, backup);
            }
            else File.Move(temporary, FilePath);
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            finally { _gate.Release(); }
        }
    }

    /// <summary>独立上下文读取原文件，测试计划上下文只读取 CSV 模板片段。</summary>
    private async Task<JObject?> ReadTemplateDocumentAsync(CancellationToken cancellationToken = default)
    {
        if (!TestPlanFile.IsPlanPath(FilePath))
            return JObject.Parse(await File.ReadAllTextAsync(FilePath, cancellationToken));
        var plan = await TestPlanFile.ReadAsync(FilePath, cancellationToken);
        return plan["CsvTemplate"] switch
        {
            null => null,
            { Type: JTokenType.Null } => null,
            JObject template => template,
            _ => throw new InvalidDataException("测试计划中的 CSV 模板结构无效。")
        };
    }
}
