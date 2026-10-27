using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace Instrument.Units;

public enum QuantityKind { ElectricCurrent, Voltage, Power }
public enum UnitId { Ampere, Milliampere, Microampere, Volt, Millivolt, Watt, Milliwatt, Microwatt }

/// <summary>
/// 物理量单位定义及其基准单位换算系数。
/// </summary>
/// <param name="Id">稳定标识。</param>
/// <param name="Code">用于协议和存储的单位代码。</param>
/// <param name="Symbol">单位显示符号。</param>
/// <param name="Quantity">物理量类型。</param>
/// <param name="ScaleToBase">换算到基准单位的系数。</param>
public sealed record UnitDefinition(UnitId Id, string Code, string Symbol, QuantityKind Quantity, decimal ScaleToBase);
/// <summary>
/// 包含数值和目标单位的物理量。
/// </summary>
/// <param name="Value">当前值。</param>
/// <param name="Unit">数值单位。</param>
public readonly record struct PhysicalValue(decimal Value, UnitId Unit)
{
    /// <summary>
    /// 将当前物理量换算为指定单位。
    /// </summary>
    /// <param name="target">换算后的目标单位。</param>
    /// <returns>包含数值和目标单位的物理量。</returns>
    public PhysicalValue In(UnitId target) => UnitCatalog.Convert(this, target);
    /// <summary>
    /// 换算到基准单位后的数值。
    /// </summary>
    public decimal BaseValue => In(UnitCatalog.BaseUnit(UnitCatalog.Get(Unit).Quantity).Id).Value;
}

/// <summary>
/// SI 线性单位唯一目录。协议/存储使用 Code，界面使用 Symbol；未知单位和跨量纲换算明确失败。
/// </summary>
public static class UnitCatalog
{
    /// <summary>
    /// 全部支持的物理量单位。
    /// </summary>
    public static IReadOnlyList<UnitDefinition> All { get; } = Array.AsReadOnly(new[]
    {
        new UnitDefinition(UnitId.Ampere, "A", "A", QuantityKind.ElectricCurrent, 1m),
        new UnitDefinition(UnitId.Milliampere, "mA", "mA", QuantityKind.ElectricCurrent, .001m),
        new UnitDefinition(UnitId.Microampere, "uA", "μA", QuantityKind.ElectricCurrent, .000001m),
        new UnitDefinition(UnitId.Volt, "V", "V", QuantityKind.Voltage, 1m),
        new UnitDefinition(UnitId.Millivolt, "mV", "mV", QuantityKind.Voltage, .001m),
        new UnitDefinition(UnitId.Watt, "W", "W", QuantityKind.Power, 1m),
        new UnitDefinition(UnitId.Milliwatt, "mW", "mW", QuantityKind.Power, .001m),
        new UnitDefinition(UnitId.Microwatt, "uW", "μW", QuantityKind.Power, .000001m)
    });
    private static readonly IReadOnlyDictionary<string, UnitDefinition> ByCode = CreateCodes();
    /// <summary>
    /// 构建支持的单位代码索引。
    /// </summary>
    /// <returns>单位代码与单位定义的对应表。</returns>
    private static IReadOnlyDictionary<string, UnitDefinition> CreateCodes()
    {
        var result = new Dictionary<string, UnitDefinition>(StringComparer.Ordinal);
        foreach (var unit in All)
            foreach (var code in new[] { unit.Code, unit.Symbol, unit.Symbol.Replace('μ', 'µ') }.Distinct())
                result.Add(code, unit);
        return new ReadOnlyDictionary<string, UnitDefinition>(result);
    }
    /// <summary>
    /// 按单位标识取得单位定义。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>包含单位代码、符号、物理量及换算系数的单位定义。</returns>
    public static UnitDefinition Get(UnitId id) => All.SingleOrDefault(u => u.Id == id)
        ?? throw new ArgumentOutOfRangeException(nameof(id), "未知单位。");
    /// <summary>
    /// 根据单位代码或显示符号查找单位定义。
    /// </summary>
    /// <param name="code">单位代码或显示符号。</param>
    /// <returns>识别出的单位定义。</returns>
    public static UnitDefinition Parse(string code) => ByCode.TryGetValue(code?.Trim() ?? "", out var unit)
        ? unit : throw new ArgumentException($"未知单位“{code}”。", nameof(code));
    /// <summary>
    /// 取得指定物理量支持的全部单位。
    /// </summary>
    /// <param name="quantity">物理量类型。</param>
    /// <returns>包含单位代码、符号、物理量及换算系数的单位定义集合。</returns>
    public static IReadOnlyList<UnitDefinition> For(QuantityKind quantity)
    {
        var units = All.Where(u => u.Quantity == quantity).ToArray();
        return units.Length > 0 ? Array.AsReadOnly(units) : throw new ArgumentOutOfRangeException(nameof(quantity));
    }
    /// <summary>
    /// 获取物理量使用的基准单位。
    /// </summary>
    /// <param name="quantity">物理量类型。</param>
    /// <returns>包含单位代码、符号、物理量及换算系数的单位定义。</returns>
    public static UnitDefinition BaseUnit(QuantityKind quantity) => For(quantity).Single(u => u.ScaleToBase == 1m);
    /// <summary>
    /// 验证物理量一致后，将数值换算为目标单位。
    /// </summary>
    /// <param name="input">输入值。</param>
    /// <param name="targetId">目标单位标识。</param>
    /// <returns>包含数值和目标单位的物理量。</returns>
    public static PhysicalValue Convert(PhysicalValue input, UnitId targetId)
    {
        var source = Get(input.Unit); var target = Get(targetId);
        if (source.Quantity != target.Quantity) throw new InvalidOperationException("不同物理量的单位不能直接换算。");
        var ratio = source.ScaleToBase / target.ScaleToBase;
        var value = checked(input.Value * ratio);
        if (input.Value != 0m && (value == 0m || value / ratio != input.Value))
            throw new OverflowException("换算超出档位配置的十进制精度。");
        return new(value, targetId);
    }
    /// <summary>
    /// 解析带有单位的输入数值。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <param name="unit">数值单位。</param>
    /// <param name="expected">预期的物理量类型。</param>
    /// <returns>包含数值和目标单位的物理量。</returns>
    public static PhysicalValue ParseValue(decimal value, string unit, QuantityKind expected)
    {
        var definition = Parse(unit);
        if (definition.Quantity != expected) throw new ArgumentException($"单位 {definition.Symbol} 与档位物理量不匹配。");
        return new(value, definition.Id);
    }
    /// <summary>
    /// 档位输入不接受千分位，也不允许 decimal.Parse 静默舍入超出精度的小数。
    /// </summary>
    /// <param name="text">文本内容。</param>
    /// <param name="culture">区域格式设置。</param>
    /// <returns>解析或换算后的十进制数值。</returns>
    public static decimal ParseNumber(string text, CultureInfo? culture = null)
    {
        var normalized = (text ?? "").Trim().Replace((culture ?? CultureInfo.CurrentCulture).NumberFormat.NumberDecimalSeparator, ".");
        if (normalized.Length > 128 || !decimal.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            throw new FormatException("请输入可表示的十进制数值（不含千分位）。");
        static (BigInteger Coefficient, int Exponent) Canonical(string number)
        {
            var match = Regex.Match(number, @"^([+-]?)(\d+(?:\.\d*)?|\.\d+)(?:[eE]([+-]?\d+))?$");
            if (!match.Success) throw new FormatException("请输入有效的十进制数值。");
            var digits = match.Groups[2].Value;
            var exponent = 0;
            if (match.Groups[3].Success && !int.TryParse(match.Groups[3].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent))
                throw new OverflowException("数值指数超出范围。");
            if (exponent is < -1000 or > 1000) throw new OverflowException("数值指数超出范围。");
            exponent -= digits.Contains('.') ? digits.Length - digits.IndexOf('.') - 1 : 0;
            var coefficient = BigInteger.Parse((match.Groups[1].Value == "-" ? "-" : "") + digits.Replace(".", ""), CultureInfo.InvariantCulture);
            if (coefficient == 0) return (BigInteger.Zero, 0);
            while (coefficient % 10 == 0) { coefficient /= 10; exponent++; }
            return (coefficient, exponent);
        }
        if (Canonical(normalized) != Canonical(value.ToString("G29", CultureInfo.InvariantCulture)))
            throw new OverflowException("输入超出档位配置的十进制精度，请减少有效位数。");
        return value;
    }
    /// <summary>
    /// 将物理量格式化为数值与单位符号组成的文本。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <param name="unit">数值单位。</param>
    /// <returns>按当前格式生成的显示文本。</returns>
    public static string Format(decimal value, string unit) => $"{value.ToString("G29", CultureInfo.CurrentCulture)} {Parse(unit).Symbol}";
    /// <summary>
    /// 将数值转换为设备协议使用的固定区域文本。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <param name="protocolUnit">设备协议要求的数值单位。</param>
    /// <returns>符合设备协议的固定区域数值文本。</returns>
    public static string ProtocolNumber(PhysicalValue value, UnitId protocolUnit)
        => value.In(protocolUnit).Value.ToString("G29", CultureInfo.InvariantCulture);
}
