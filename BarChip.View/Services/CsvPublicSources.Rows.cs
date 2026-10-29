using System.ComponentModel;
using FileOperation.Csv;

namespace BarChip.View.Services;

public sealed partial class CsvPublicSources
{
    /// <summary>
    /// 按芯片行取值的公共来源登记信息。
    /// </summary>
    /// <param name="Key">用于查找或绑定的键。</param>
    /// <param name="Label">显示标签。</param>
    /// <param name="Type">类型。</param>
    /// <param name="Read">读取当前值的回调。</param>
    private sealed record RowRegistration(string Key, string Label, Type Type, Func<CsvAggregateRecord, object?> Read);
    private readonly Dictionary<string, RowRegistration> _rowSources = new(StringComparer.Ordinal);

    /// <summary>
    /// 登记按当前 Chip 的公共信息及各工位结果计算的字段。模板只保存关联，不保存计算值或判断代码。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="label">显示标签。</param>
    /// <param name="read">读取当前值的回调。</param>
    public void RegisterRow<T>(string key, string label, Func<CsvAggregateRecord, T?> read) where T : class
    {
        if (string.IsNullOrWhiteSpace(key) || !char.IsLetter(key[0]) || key.Any(c => !char.IsLetterOrDigit(c) && c != '_'))
            throw new ArgumentException(BarChip.Language.LangService.Instance.GetValue("UiSourceIDsMustStartWithALetterAndContain"), nameof(key));
        if (key is "document" or "chip" || typeof(CsvChipInfo).GetProperty(key) is not null || _sources.ContainsKey(key))
            throw new ArgumentException(BarChip.Language.LangService.Instance.GetValue("UiSourceIDConflictsWithAnExistingOrReservedSource"), nameof(key));
        _rowSources[key] = new(key, label, typeof(T), row => read(row));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 每颗 Chip 计算一次并冻结派生字段。调用方仍负责传入稳定的测试结果快照。
    /// </summary>
    /// <param name="records">测试记录集合。</param>
    /// <returns>芯片公共数据与各工位结果的快照集合。</returns>
    public IReadOnlyList<CsvAggregateRecord> CaptureRows(IEnumerable<CsvAggregateRecord> records) => CaptureRows(records, out _);

    /// <summary>
    /// 将芯片记录转换为独立的 CSV 数据行快照。
    /// </summary>
    /// <param name="records">测试记录集合。</param>
    /// <param name="fields">字段集合。</param>
    /// <returns>芯片公共数据与各工位结果的快照集合。</returns>
    internal IReadOnlyList<CsvAggregateRecord> CaptureRows(IEnumerable<CsvAggregateRecord> records, out IReadOnlyList<CsvPublicField> fields)
    {
        var result = new List<CsvAggregateRecord>(); var descriptions = new List<CsvPublicField>();
        foreach (var record in records)
        {
            if (_rowSources.Count == 0) { result.Add(record); continue; }
            var common = SnapshotCommon(record.CommonData);
            foreach (var source in _rowSources.Values)
            {
                object? value;
                try { value = source.Read(record); }
                catch (Exception ex) { throw new InvalidOperationException(BarChip.Language.LangService.Instance.Format("UiChip0CalculationOf1Failed2", result.Count + 1, source.Label, BarChip.Language.LangService.Instance.TranslateMessage(ex.Message)), ex); }
                var snapshot = Describe(source.Type, value, source.Key + ".", source.Label, CsvValueSource.Common,
                    result.Count == 0 ? descriptions : [], 0);
                if (!common.TryAdd(source.Key, snapshot)) throw new InvalidOperationException(BarChip.Language.LangService.Instance.Format("UiChipDataAlreadyContains0ChooseAUniqueID", source.Key));
            }
            result.Add(new(common, record.TestResults));
        }
        if (result.Count == 0)
            foreach (var source in _rowSources.Values) Describe(source.Type, null, source.Key + ".", source.Label, CsvValueSource.Common, descriptions, 0);
        fields = descriptions; return result;
    }

    /// <summary>
    /// 复制当前数据行中的公共值。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <param name="depth">层级深度。</param>
    /// <returns>当前数据行公共值的独立字典。</returns>
    private static Dictionary<string, object?> SnapshotCommon(object? value, int depth = 0)
    {
        if (value is null || depth >= 4) return new(StringComparer.Ordinal);
        if (value is IReadOnlyDictionary<string, object?> dictionary)
            return dictionary.ToDictionary(p => p.Key, p => p.Value is null || p.Value is string || p.Value.GetType().IsValueType
                ? p.Value : SnapshotCommon(p.Value, depth + 1), StringComparer.Ordinal);
        return Describe(value.GetType(), value, "", BarChip.Language.LangService.Instance.GetValue("UiCurrentChip"), CsvValueSource.Common, [], depth);
    }
}

/// <summary>
/// 单颗芯片的工位结果数量汇总。
/// </summary>
/// <param name="ResultCount">操作结果数量。</param>
public sealed record CsvChipResultSummary([property: BarChip.Language.LocalizedDisplayName("UiStationResultCount")] int ResultCount);
