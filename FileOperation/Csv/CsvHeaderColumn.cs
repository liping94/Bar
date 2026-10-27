namespace FileOperation.Csv;

/// <summary>
/// 实际导出布局的一列；用于编辑器预览，不读取或修改业务数据。
/// </summary>
public sealed class CsvHeaderColumn
{
    /// <summary>
    /// 初始化 CsvHeaderColumn 实例。
    /// </summary>
    /// <param name="header">列标题。</param>
    /// <param name="propertyName">属性元数据名称。</param>
    /// <param name="testResultIndex">测试结果索引。</param>
    public CsvHeaderColumn(string header, string propertyName, int? testResultIndex)
    {
        Header = header;
        PropertyName = propertyName;
        TestResultIndex = testResultIndex;
    }

    /// <summary>
    /// 列标题。
    /// </summary>
    public string Header { get; }
    /// <summary>
    /// 属性元数据名称。
    /// </summary>
    public string PropertyName { get; }
    /// <summary>
    /// 测试结果索引。
    /// </summary>
    public int? TestResultIndex { get; }
}
