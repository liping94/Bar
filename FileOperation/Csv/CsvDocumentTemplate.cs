using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace FileOperation.Csv;

/// <summary>
/// 由可选说明行和固定列数的数据表组成的完整 CSV 文档模板。
/// </summary>
public sealed class CsvDocumentTemplate
{
    /// <summary>
    /// 完整 CSV 文件模板的结构版本。
    /// </summary>
    public int Version { get; set; } = 1;
    /// <summary>
    /// CSV 字段分隔符。
    /// </summary>
    public string SplitChar { get; set; } = ",";
    /// <summary>
    /// 测试对象中提供稳定匹配键的属性路径。
    /// </summary>
    public string TestKeyPath { get; set; } = "StationId";
    /// <summary>
    /// CSV 文件开头的说明行。
    /// </summary>
    public List<List<CsvValueBinding>> PreambleRows { get; set; } = new();
    /// <summary>
    /// 列集合。
    /// </summary>
    public List<CsvDocumentColumn> Columns { get; set; } = new();
    /// <summary>
    /// 可选的编辑定义；实际导出使用编译后的列和说明行。
    /// </summary>
    public Newtonsoft.Json.Linq.JObject? Designer { get; set; }
}

[JsonConverter(typeof(StringEnumConverter))]
public enum CsvValueSource { Literal, Document, Common, Test }

public sealed class CsvValueBinding
{
    /// <summary>
    /// 数据来源。
    /// </summary>
    public CsvValueSource Source { get; set; }
    /// <summary>
    /// 文本内容。
    /// </summary>
    public string Text { get; set; } = "";
    /// <summary>
    /// 属性访问路径。
    /// </summary>
    public string Path { get; set; } = "";
    /// <summary>
    /// 数据行中工位结果的稳定匹配键。
    /// </summary>
    public string TestKey { get; set; } = "";
    /// <summary>
    /// 相对于所选来源的集合路径；选择元素后再按 Path 读取其属性。
    /// </summary>
    public string CollectionPath { get; set; } = "";
    /// <summary>
    /// 集合元素的稳定标识属性路径。
    /// </summary>
    public string ItemKeyPath { get; set; } = "PointId";
    /// <summary>
    /// 当前条目键。
    /// </summary>
    public string ItemKey { get; set; } = "";
    /// <summary>
    /// 值的输出格式。
    /// </summary>
    public string Format { get; set; } = "";
    /// <summary>
    /// 说明单元格可连接固定文字和文件级字段。任一字段缺值时，整个单元格留空。
    /// </summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public List<CsvValueBinding>? Parts { get; set; }
}

public sealed class CsvDocumentColumn
{
    /// <summary>
    /// 列标题。
    /// </summary>
    public string Header { get; set; } = "";
    /// <summary>
    /// 当前值。
    /// </summary>
    public CsvValueBinding Value { get; set; } = new();
}

public sealed class CsvDocumentPreview
{
    /// <summary>
    /// 初始化 CsvDocumentPreview 实例。
    /// </summary>
    /// <param name="rows">行集合。</param>
    /// <param name="headerRowIndex">表头所在行的索引。</param>
    /// <param name="csvText">CSV 文件的文本预览。</param>
    internal CsvDocumentPreview(IReadOnlyList<IReadOnlyList<string>> rows, int headerRowIndex, string csvText)
        => (Rows, HeaderRowIndex, CsvText) = (rows, headerRowIndex, csvText);
    /// <summary>
    /// 行集合。
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> Rows { get; }
    /// <summary>
    /// Zero-based logical CSV record index; quoted newlines do not increase this index.
    /// </summary>
    public int HeaderRowIndex { get; }
    /// <summary>
    /// CSV 文件的文本预览。
    /// </summary>
    public string CsvText { get; }
}

/// <summary>
/// 导出器与编辑器共用的模板错误位置信息。
/// </summary>
public sealed class CsvDocumentException : InvalidOperationException
{
    /// <summary>
    /// 初始化 CsvDocumentException 实例。
    /// </summary>
    /// <param name="message">提示或日志消息。</param>
    /// <param name="columnIndex">当前列索引。</param>
    /// <param name="preambleRowIndex">说明区中的行索引。</param>
    /// <param name="preambleCellIndex">说明区中的单元格索引。</param>
    /// <param name="inner">底层对象或原始异常。</param>
    public CsvDocumentException(string message, int? columnIndex = null, int? preambleRowIndex = null,
        int? preambleCellIndex = null, Exception? inner = null) : base(message, inner)
        => (ColumnIndex, PreambleRowIndex, PreambleCellIndex) = (columnIndex, preambleRowIndex, preambleCellIndex);
    /// <summary>
    /// 当前列索引。
    /// </summary>
    public int? ColumnIndex { get; }
    /// <summary>
    /// 说明区中的行索引。
    /// </summary>
    public int? PreambleRowIndex { get; }
    /// <summary>
    /// 说明区中的单元格索引。
    /// </summary>
    public int? PreambleCellIndex { get; }
}

public static class CsvDocumentJson
{
    /// <summary>
    /// 配置参数。
    /// </summary>
    private static JsonSerializerSettings Settings => new()
    {
        TypeNameHandling = TypeNameHandling.None, MaxDepth = 32,
        Formatting = Formatting.Indented, MissingMemberHandling = MissingMemberHandling.Error
    };
    /// <summary>
    /// 将数据对象转换为持久化或传输内容。
    /// </summary>
    /// <param name="template">CSV 文件模板。</param>
    /// <returns>序列化后的文档文本或消息字节。</returns>
    public static string Serialize(CsvDocumentTemplate template) => JsonConvert.SerializeObject(template, Settings);
    /// <summary>
    /// 将保存的文本或字节还原为数据对象。
    /// </summary>
    /// <param name="json">JSON 配置内容。</param>
    /// <returns>经过验证的完整 CSV 文件模板。</returns>
    public static CsvDocumentTemplate Deserialize(string json)
    {
        var template = JsonConvert.DeserializeObject<CsvDocumentTemplate>(json.TrimStart('\ufeff'), Settings)
            ?? throw new ArgumentException("模板内容不能为空。");
        CsvExport.ValidateDocumentTemplate(template);
        return template;
    }
}
