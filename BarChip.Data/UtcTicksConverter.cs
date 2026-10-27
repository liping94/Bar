using System.Data;
using System.Globalization;
using SqlSugar;

namespace BarChip.Data;

/// <summary>
/// 使用 UTC ticks 保留不同数据库中的时间点及亚毫秒精度。
/// </summary>
public sealed class UtcTicksConverter : ISugarDataConverter
{
    /// <summary>
    /// 将日期时间参数转换为 UTC ticks 存储值。
    /// </summary>
    /// <param name="columnValue">数据列的原始值。</param>
    /// <param name="i">当前索引。</param>
    /// <returns>转换后的数据库参数。</returns>
    public SugarParameter ParameterConverter<T>(object columnValue, int i)
    {
        object ticks = columnValue switch
        {
            null or DBNull => DBNull.Value,
            DateTimeOffset offset => offset.UtcDateTime.Ticks,
            DateTime date when date.Kind != DateTimeKind.Unspecified => date.ToUniversalTime().Ticks,
            DateTime => throw new ArgumentException("时间值必须指定 UTC 或本地时区。"),
            _ => throw new ArgumentException("UTC 时间字段的值无效。")
        };
        return new SugarParameter("@utc" + i, ticks) { DbType = System.Data.DbType.Int64 };
    }

    /// <summary>
    /// 将数据库查询结果还原为日期时间值。
    /// </summary>
    /// <param name="dataRecord">当前数据库记录。</param>
    /// <param name="dataRecordIndex">数据库记录中的列索引。</param>
    /// <returns>转换或读取到的指定类型对象。</returns>
    public T QueryConverter<T>(IDataRecord dataRecord, int dataRecordIndex)
    {
        if (dataRecord.IsDBNull(dataRecordIndex)) return default!;
        var ticks = Convert.ToInt64(dataRecord.GetValue(dataRecordIndex), CultureInfo.InvariantCulture);
        var type = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        object value = type == typeof(DateTimeOffset) ? (object)new DateTimeOffset(ticks, TimeSpan.Zero) : new DateTime(ticks, DateTimeKind.Utc);
        return (T)value;
    }
}
