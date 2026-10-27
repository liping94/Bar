using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace FileOperation.Csv;

public class CsvProfile
{
    /// <summary>
    /// CSV 数据分隔符。
    /// </summary>
    [JsonProperty("splitChar")]
    public string SplitChar { get; set; } = ",";

    /// <summary>
    /// 前缀与列名之间的连接符。
    /// </summary>
    [JsonProperty("headerJoinChar")]
    public string HeaderJoinChar { get; set; } = "_";

    /// <summary>
    /// 可用于聚合导出的全局前缀，数组顺序即输出顺序。
    /// </summary>
    [JsonProperty("prefix")]
    public string[] Prefix { get; set; } = Array.Empty<string>();

    /// <summary>
    /// 条目集合。
    /// </summary>
    [JsonProperty("items")]
    public List<CsvItem> Items { get; set; } = new List<CsvItem>();
}

public class CsvItem
{
    /// <summary>
    /// 表头名称。
    /// </summary>
    [JsonProperty("columnName")]
    public string ColumnName { get; set; } = string.Empty;

    /// <summary>
    /// 公开属性的点分路径。
    /// </summary>
    [JsonProperty("propertyName")]
    public string PropertyName { get; set; } = string.Empty;

    /// <summary>
    /// 是否为按全局前缀展开的载台数据字段。默认 false。
    /// </summary>
    [JsonProperty("side")]
    public bool Side { get; set; }
}
