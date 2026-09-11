using System;
using System.Collections.Generic;
using System.Linq;

namespace FileOperation.Csv;

/// <summary>
/// 一条聚合 CSV 记录的公共数据和测试结果数组。
/// </summary>
public sealed class CsvAggregateRecord
{
    public CsvAggregateRecord(object? commonData, IEnumerable<object?> testResults)
    {
        CommonData = commonData;
        TestResults = testResults?.ToArray()
            ?? throw new ArgumentNullException(nameof(testResults));
    }

    public object? CommonData { get; }

    public IReadOnlyList<object?> TestResults { get; }
}
