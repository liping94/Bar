using System.Data;
using System.Globalization;
using SqlSugar;

namespace BarChip.Data;

/// <summary>UTC ticks preserve the same instant and sub-millisecond precision in all four stores.</summary>
public sealed class UtcTicksConverter : ISugarDataConverter
{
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

    public T QueryConverter<T>(IDataRecord dataRecord, int dataRecordIndex)
    {
        if (dataRecord.IsDBNull(dataRecordIndex)) return default!;
        var ticks = Convert.ToInt64(dataRecord.GetValue(dataRecordIndex), CultureInfo.InvariantCulture);
        var type = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        object value = type == typeof(DateTimeOffset) ? (object)new DateTimeOffset(ticks, TimeSpan.Zero) : new DateTime(ticks, DateTimeKind.Utc);
        return (T)value;
    }
}
