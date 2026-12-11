using System.Security.Cryptography;
using System.Text;
using BarChip.Common.Models;

namespace BarChip.Flow.Operation;

/// <summary>统一创建完整轮次身份；同一实例交给该 Bar 的所有工位，复测新建。</summary>
public static class ProductionRun
{
    public static BarTestRun Create(Guid barId, string barName, int chipCount, IEnumerable<TestRunStation> stations,
        string configurationJson, string? operatorName, bool simulation = false, Guid? previousRunId = null,
        bool? independent = null, IEnumerable<int>? expectedChipNumbers = null)
    {
        var chipNumbers = expectedChipNumbers?.ToArray() ?? Enumerable.Range(1, chipCount).ToArray();
        if (chipNumbers.Length == 0 || chipNumbers.Any(number => number < 1 || number > chipCount)
            || chipNumbers.Distinct().Count() != chipNumbers.Length)
            throw new ArgumentException("预期 Chip 编号必须唯一且位于 Bar 的芯片数量范围内。", nameof(expectedChipNumbers));
        return new BarTestRun
        {
            BarId = barId, BarNo = barName, Operator = operatorName, StartedAt = DateTimeOffset.Now,
            RetestOfRunId = previousRunId == Guid.Empty ? null : previousRunId,
            Simulation = simulation, Independent = independent, ConfigurationJson = configurationJson,
            ConfigurationVersion = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(configurationJson))),
            RuleVersion = "1",
            ExpectedChips =
            [
               .. chipNumbers.Select(number => new TestRunChip { ChipId = $"{barId:N}/{number}", ChipNumber = number })
            ],
            ExpectedStations = [.. stations.Select(s => s.Snapshot())]
        };
    }
}
