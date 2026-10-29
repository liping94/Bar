using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using FileOperation.Csv;

namespace BarChip.View.Services;

/// <summary>
/// 管理显式登记的 CSV 公共对象来源及其属性快照。
/// </summary>
public sealed partial class CsvPublicSources
{
    /// <summary>
    /// 文件公共来源的登记信息。
    /// </summary>
    /// <param name="Key">用于查找或绑定的键。</param>
    /// <param name="Label">显示标签。</param>
    /// <param name="Type">类型。</param>
    /// <param name="Read">读取当前值的回调。</param>
    private sealed record Registration(string Key, string Label, Type Type, Func<object?> Read);
    private readonly Dictionary<string, Registration> _sources = new(StringComparer.Ordinal);
    public event EventHandler? Changed;

    /// <summary>
    /// 登记允许在模板中选择的文件级公共对象来源。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="label">显示标签。</param>
    /// <param name="read">读取当前值的回调。</param>
    public void Register<T>(string key, string label, Func<T?> read) where T : class
    {
        if (string.IsNullOrWhiteSpace(key) || !char.IsLetter(key[0]) || key.Any(c => !char.IsLetterOrDigit(c) && c != '_'))
            throw new ArgumentException(BarChip.Language.LangService.Instance.GetValue("UiSourceIDsMustStartWithALetterAndContain"), nameof(key));
        if (key is "document" or "chip" || typeof(CsvFileInfo).GetProperty(key) is not null || _rowSources.ContainsKey(key)) throw new ArgumentException(BarChip.Language.LangService.Instance.GetValue("UiSourceIDConflictsWithAnExistingOrReservedSource"));
        _sources[key] = new(key, label, typeof(T), () => read());
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 移除指定公共来源并通知编辑器刷新。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    public void Remove(string key) { if (_sources.Remove(key) | _rowSources.Remove(key)) Changed?.Invoke(this, EventArgs.Empty); }

    /// <summary>
    /// 捕获已登记公共对象的可导出属性值。
    /// </summary>
    /// <param name="file">文件级公共信息。</param>
    /// <returns>可选公共字段说明及本次捕获的值快照。</returns>
    public (IReadOnlyList<CsvPublicField> Fields, Dictionary<string, object?> Values) Capture(CsvFileInfo file)
    {
        var fields = new List<CsvPublicField>();
        var values = Describe(typeof(CsvFileInfo), file, "", BarChip.Language.LangService.Instance.GetValue("UiTestFileSample"), CsvValueSource.Document, fields, 0);
        foreach (var source in _sources.Values)
            values.Add(source.Key, Describe(source.Type, source.Read(), source.Key + ".", source.Label,
                CsvValueSource.Document, fields, 0));
        Describe(typeof(CsvChipInfo), new CsvChipInfo { BarId = file.BarId, ChipNumber = 1, SlotNumber = 1 },
            "", BarChip.Language.LangService.Instance.GetValue("UiCurrentChipSample"), CsvValueSource.Common, fields, 0);
        return (fields, values);
    }

    /// <summary>
    /// 结合调用方提供的历史文件信息，捕获本次导出的公共值快照。
    /// </summary>
    /// <param name="file">文件级公共信息。</param>
    /// <returns>以来源键组织的文件级公共值快照。</returns>
    public IReadOnlyDictionary<string, object?> CaptureDocument(CsvFileInfo file) => Capture(file).Values;

    /// <summary>
    /// 读取已登记来源的可选属性说明。
    /// </summary>
    /// <param name="type">类型。</param>
    /// <param name="instance">共享实例。</param>
    /// <param name="prefix">名称前缀。</param>
    /// <param name="label">显示标签。</param>
    /// <param name="source">数据来源。</param>
    /// <param name="fields">字段集合。</param>
    /// <param name="depth">层级深度。</param>
    /// <returns>当前对象可导出属性的值快照。</returns>
    private static Dictionary<string, object?> Describe(Type type, object? instance, string prefix, string label,
        CsvValueSource source, List<CsvPublicField> fields, int depth)
    {
        var snapshot = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (depth >= 4) return snapshot;
        foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(p => p.GetMethod?.IsPublic == true && p.GetIndexParameters().Length == 0 && p.GetCustomAttribute<BrowsableAttribute>()?.Browsable != false))
        {
            var valueType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            var scalar = valueType.IsPrimitive || valueType.IsEnum || valueType == typeof(string) || valueType == typeof(decimal)
                || valueType == typeof(DateTime) || valueType == typeof(DateTimeOffset) || valueType == typeof(Guid) || valueType == typeof(TimeSpan);
            if (!scalar && (typeof(System.Collections.IEnumerable).IsAssignableFrom(valueType) || valueType == typeof(object))) continue;
            object? value;
            try { value = instance is null ? null : property.GetValue(instance); }
            catch (Exception ex) { throw new InvalidOperationException(BarChip.Language.LangService.Instance.Format("UiCannotRead12FromCommonSource0", label, prefix, property.Name), ex); }
            var path = prefix + property.Name;
            if (scalar)
            {
                snapshot[property.Name] = value;
                fields.Add(new(property.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName ?? property.Name, label,
                    path, source, value is null ? BarChip.Language.LangService.Instance.GetValue("UiEmpty") : Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""));
            }
            else snapshot[property.Name] = Describe(valueType, value, path + ".", label, source, fields, depth + 1);
        }
        return snapshot;
    }
}

/// <summary>
/// 模板可选择的公共字段说明。
/// </summary>
/// <param name="Label">显示标签。</param>
/// <param name="SourceLabel">数据来源标签。</param>
/// <param name="Path">属性访问路径。</param>
/// <param name="Source">数据来源。</param>
/// <param name="Preview">预览数据。</param>
public sealed record CsvPublicField(string Label, string SourceLabel, string Path, CsvValueSource Source, string Preview)
{
    /// <summary>
    /// 界面说明文字。
    /// </summary>
    public string Display => SourceLabel + " · " + Label;
    /// <summary>
    /// 数据或设备绑定。
    /// </summary>
    public CsvValueBinding Binding => new() { Source = Source, Path = Path };
}

public sealed class CsvFileInfo
{
    /// <summary>
    /// Bar 编号。
    /// </summary>
    [BarChip.Language.LocalizedDisplayName("UiBarID")] public string? BarId { get; set; }
    /// <summary>
    /// Bar 名称。
    /// </summary>
    [BarChip.Language.LocalizedDisplayName("UiBarName")] public string? BarName { get; set; }
    /// <summary>
    /// 产品型号。
    /// </summary>
    [BarChip.Language.LocalizedDisplayName("UiProductModel")] public string? Product { get; set; }
    /// <summary>
    /// 批次。
    /// </summary>
    [BarChip.Language.LocalizedDisplayName("UiBatch")] public string? Batch { get; set; }
    /// <summary>
    /// 晶圆。
    /// </summary>
    [BarChip.Language.LocalizedDisplayName("UiWafer")] public string? Wafer { get; set; }
    /// <summary>
    /// 测试人员。
    /// </summary>
    [BarChip.Language.LocalizedDisplayName("UiTester")] public string? Tester { get; set; }
    /// <summary>
    /// 测试开始时间。
    /// </summary>
    [BarChip.Language.LocalizedDisplayName("UiTestStartTime")] public DateTimeOffset? TestStartTime { get; set; }
    /// <summary>
    /// 测试完成时间。
    /// </summary>
    [BarChip.Language.LocalizedDisplayName("UiTestCompletionTime")] public DateTimeOffset? TestEndTime { get; set; }
    /// <summary>
    /// 导出时间。
    /// </summary>
    [BarChip.Language.LocalizedDisplayName("UiExportTime")] public DateTimeOffset? ExportTime { get; set; }
}
public sealed class CsvChipInfo
{
    /// <summary>
    /// Bar 编号。
    /// </summary>
    [BarChip.Language.LocalizedDisplayName("UiBarID")] public string? BarId { get; set; }
    /// <summary>
    /// Chip 编号。
    /// </summary>
    [BarChip.Language.LocalizedDisplayName("UiChipNumber")] public int ChipNumber { get; set; }
    /// <summary>
    /// 孔位。
    /// </summary>
    [BarChip.Language.LocalizedDisplayName("UiSlot")] public int SlotNumber { get; set; }
}
/// <summary>
/// 允许模板读取的型号和软件版本信息。
/// </summary>
/// <param name="ModelName">型号或编辑模型名称。</param>
/// <param name="ModelCode">测试型号编码。</param>
/// <param name="SoftwareVersion">软件版本。</param>
public sealed record CsvSystemInfo(
    [property: BarChip.Language.LocalizedDisplayName("UiCurrentModel")] string? ModelName, [property: BarChip.Language.LocalizedDisplayName("UiModelCode")] string? ModelCode,
    [property: BarChip.Language.LocalizedDisplayName("UiSoftwareVersion")] string? SoftwareVersion);
