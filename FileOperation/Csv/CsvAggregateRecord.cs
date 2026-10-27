using System;
using System.Collections.Generic;
using System.Linq;

namespace FileOperation.Csv;

/// <summary>
/// 一条聚合 CSV 记录的公共数据和测试结果数组。
/// </summary>
public sealed class CsvAggregateRecord
{
    /// <summary>
    /// 初始化 CsvAggregateRecord 实例。
    /// </summary>
    /// <param name="commonData">数据行的公共值。</param>
    /// <param name="testResults">工位测试结果集合。</param>
    public CsvAggregateRecord(object? commonData, IEnumerable<object?> testResults)
    {
        CommonData = commonData;
        TestResults = testResults?.ToArray()
            ?? throw new ArgumentNullException(nameof(testResults));
    }

    /// <summary>
    /// 数据行的公共值。
    /// </summary>
    public object? CommonData { get; }

    /// <summary>
    /// 工位测试结果集合。
    /// </summary>
    public IReadOnlyList<object?> TestResults { get; }
}
