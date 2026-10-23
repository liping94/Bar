namespace FileOperation.Csv;

/// <summary>实际导出布局的一列；用于编辑器预览，不读取或修改业务数据。</summary>
public sealed class CsvHeaderColumn
{
    public CsvHeaderColumn(string header, string propertyName, int? testResultIndex)
    {
        Header = header;
        PropertyName = propertyName;
        TestResultIndex = testResultIndex;
    }

    public string Header { get; }
    public string PropertyName { get; }
    public int? TestResultIndex { get; }
}
