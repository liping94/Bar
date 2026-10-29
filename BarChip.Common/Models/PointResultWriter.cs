using System.Globalization;
using System.Linq.Expressions;

namespace BarChip.Common.Models;

/// <summary>所有集合共用的结果写入器，写入完整对象并隔离调用方后续修改。</summary>
public static class PointResultWriter
{
    public static void Record<T>(ResultItem result, PointPlan plan, Expression<Func<ResultItem, List<T>>> selector,
        MeasurementPoint point, T measurement) where T : ResultPointBase
    {
        ArgumentNullException.ThrowIfNull(measurement);
        var collection = GradeMetadata.Collection(selector);
        if (point.SourceId != collection.SourceId || !plan.Contains(point))
            throw new InvalidOperationException("结果点不属于目标集合的本次运行计划。");
        var copy = DataSnapshot.Copy(measurement); copy.PointId = point.PointId;
        foreach (var member in GradeMetadata.Describe(typeof(ResultItem)).Where(m => m.Collection?.Id == collection.Id))
        {
            var value = GradeMetadata.Read(copy, member.Access);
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
