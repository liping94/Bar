using System.Globalization;
using System.Linq.Expressions;
using BarChip.Common.Models.Conditions;

namespace BarChip.Common.Models;

/// <summary>由计量结果显式指定需要按测量点补偿的原始指标。</summary>
internal interface ICompensatedMeteringResult
{
    void ApplyCompensation(LinearCompensation compensation);
}

/// <summary>所有集合共用的结果写入器，写入完整对象并隔离调用方后续修改。</summary>
public static class PointResultWriter
{
    public static void Record<T>(ResultItem result, PointPlan plan, Expression<Func<ResultItem, List<T>>> selector,
        MeasurementPoint point, T measurement) where T : ResultPointBase
    {
        ArgumentNullException.ThrowIfNull(measurement);
        var collection = ResultMetadata.Collection(selector);
        if (point.SourceId != collection.SourceId || !plan.Contains(point))
            throw new InvalidOperationException("结果点不属于目标集合的本次运行计划。");
        var copy = DataSnapshot.Copy(measurement); copy.PointId = point.PointId;
        // 对本次写入的结果副本应用补偿，保留调用方持有的原始值。
        if (copy is ICompensatedMeteringResult compensated)
            compensated.ApplyCompensation(point.Configuration<ConditionBaseItem>().Compensation);
        foreach (var member in ResultMetadata.Fields(typeof(ResultItem)).Where(field => field.Collection == collection && ResultMetadata.IsNumber(field.ValueType)))
        {
            var value = member.Read(copy);
            if (value is not null && !double.IsFinite(Convert.ToDouble(value, CultureInfo.InvariantCulture)))
                throw new ArgumentException($"指标 {member.Label} 必须为有限数值；缺测使用 null。");
        }
        var points = (collection.Read(result) as List<T> ?? []).ToList();
        if (points.Any(p => p is null || p.PointId == Guid.Empty) || points.Select(p => p.PointId).Distinct().Count() != points.Count)
            throw new InvalidOperationException("结果集合包含空点或重复点身份。");
        var index = points.FindIndex(p => p.PointId == point.PointId);
        if (index < 0) points.Add(copy); else points[index] = copy;
        collection.Write(result, points);
    }
}
