using Instrument.Units;

namespace Instrument.Models;

public enum SourceRangeRole { Current, Voltage, Power, Backlight }

/// <summary>
/// 从测试执行快照提交的档位请求；按 Key 租用时先验证，再允许测量。
/// </summary>
/// <param name="Role">档位所属的物理量角色。</param>
/// <param name="ModelId">设备型号标识。</param>
/// <param name="RangeId">档位的稳定标识。</param>
/// <param name="CapabilityVersion">型号能力定义版本。</param>
/// <param name="Value">当前值。</param>
/// <param name="UnitCode">单位代码。</param>
public sealed record SourceRangeRequest(SourceRangeRole Role, string ModelId, string RangeId,
    string CapabilityVersion, decimal Value, string UnitCode);

/// <summary>
/// 档位角色的名称、说明及物理量定义。
/// </summary>
/// <param name="Role">档位所属的物理量角色。</param>
/// <param name="Title">标题。</param>
/// <param name="Description">描述信息。</param>
/// <param name="Quantity">物理量类型。</param>
public sealed record SourceRangeRoleDefinition(SourceRangeRole Role, string Title, string Description, QuantityKind Quantity);

public static class SourceRangeRoles
{
    /// <summary>
    /// 全部条目。
    /// </summary>
    public static IReadOnlyList<SourceRangeRoleDefinition> All { get; } = Array.AsReadOnly([
       new SourceRangeRoleDefinition(SourceRangeRole.Current, "电流档位", "LD 驱动电流量程", QuantityKind.ElectricCurrent),
        new SourceRangeRoleDefinition(SourceRangeRole.Voltage, "电压档位", "电压测量量程", QuantityKind.Voltage),
        new SourceRangeRoleDefinition(SourceRangeRole.Power, "功率档位", "前光探测电流量程；光功率换算由标定处理", QuantityKind.ElectricCurrent),
        new SourceRangeRoleDefinition(SourceRangeRole.Backlight, "背光档位", "背光探测电流量程；光功率换算由标定处理", QuantityKind.ElectricCurrent)
    ]);
    /// <summary>
    /// 获取指定键对应的值。
    /// </summary>
    /// <param name="role">档位所属的物理量角色。</param>
    /// <returns>档位角色的名称、说明及物理量定义。</returns>
    public static SourceRangeRoleDefinition Get(SourceRangeRole role) => All.SingleOrDefault(r => r.Role == role)
        ?? throw new ArgumentOutOfRangeException(nameof(role));
}

/// <summary>
/// 型号提供的不可变定义。Verified 只能来自代码能力提供器，不能由设备配置声明。
/// </summary>
/// <param name="Id">稳定标识。</param>
/// <param name="Role">档位所属的物理量角色。</param>
/// <param name="Value">当前值。</param>
/// <param name="UnitCode">单位代码。</param>
/// <param name="ProtocolKey">设备协议使用的档位键。</param>
/// <param name="Verified">是否已经过驱动能力验证。</param>
public sealed record SourceRangeDefinition(string Id, SourceRangeRole Role, decimal Value, string UnitCode,
    string ProtocolKey, bool Verified = false)
{
    /// <summary>
    /// 换算到基准单位后的数值。
    /// </summary>
    public decimal BaseValue => UnitCatalog.ParseValue(Value, UnitCode, SourceRangeRoles.Get(Role).Quantity).BaseValue;
    /// <summary>
    /// 界面显示文本。
    /// </summary>
    public string DisplayText => UnitCatalog.Format(Value, UnitCode);
}

/// <summary>
/// 随一台硬件保存；Value/UnitCode 是待验证配置或型号定义快照。不能修改既有 ID 的物理含义。
/// </summary>
public sealed record ConfiguredSourceRange
{
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public string Id { get; init; } = "";
    /// <summary>
    /// 角色信息。
    /// </summary>
    public SourceRangeRole Role { get; init; }
    /// <summary>
    /// 当前值。
    /// </summary>
    public decimal Value { get; init; }
    /// <summary>
    /// 单位代码。
    /// </summary>
    public string UnitCode { get; init; } = "";
    /// <summary>
    /// 设备协议使用的档位键。
    /// </summary>
    public string ProtocolKey { get; init; } = "";
    /// <summary>
    /// 用户自定义别名。
    /// </summary>
    public string Alias { get; init; } = "";
    /// <summary>
    /// 是否启用。
    /// </summary>
    public bool Enabled { get; init; } = true;
    /// <summary>
    /// 是否为默认项。
    /// </summary>
    public bool IsDefault { get; init; }
    /// <summary>
    /// 根据型号声明的档位能力创建用户可保存的档位配置。
    /// </summary>
    /// <param name="range">档位或数值范围。</param>
    /// <returns>可保存的源表档位配置。</returns>
    public static ConfiguredSourceRange From(SourceRangeDefinition range) => new()
    {
        Id = range.Id, Role = range.Role, Value = range.Value, UnitCode = range.UnitCode, ProtocolKey = range.ProtocolKey
    };
}

public sealed class SourceRangeProfile
{
    /// <summary>
    /// 配置结构版本。
    /// </summary>
    public int SchemaVersion { get; set; } = 1;
    /// <summary>
    /// 源表档位配置的修订号。
    /// </summary>
    public int Revision { get; set; }
    /// <summary>
    /// 设备型号标识。
    /// </summary>
    public string ModelId { get; set; } = "";
    /// <summary>
    /// 型号能力定义版本。
    /// </summary>
    public string CapabilityVersion { get; set; } = "";
    /// <summary>
    /// 条目集合。
    /// </summary>
    public List<ConfiguredSourceRange> Entries { get; set; } = [];

    /// <summary>
    /// 检查档位角色、单位、数值、身份及默认项配置。
    /// </summary>
    /// <returns>首个无效配置的说明；通过验证时为空文本。</returns>
    public string Validate()
    {
        try
        {
            if (SchemaVersion != 1 || Entries is null) return "不支持的档位配置版本。";
            if (Entries.Count > 256) return "每台源表最多配置 256 个档位。";
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var magnitudes = new HashSet<(SourceRangeRole, decimal)>();
            var keys = new HashSet<(SourceRangeRole, string)>();
            foreach (var entry in Entries)
            {
                if (entry is null || string.IsNullOrWhiteSpace(entry.Id) || !ids.Add(entry.Id)) return "档位标识为空或重复。";
                var role = SourceRangeRoles.Get(entry.Role);
                if (entry.Value <= 0m) return $"{role.Title}量程上限必须大于 0。";
                var value = UnitCatalog.ParseValue(entry.Value, entry.UnitCode, role.Quantity).BaseValue;
                if (!magnitudes.Add((entry.Role, value))) return $"{role.Title}存在等值重复量程。";
                if (!string.IsNullOrEmpty(entry.ProtocolKey) && !System.Text.RegularExpressions.Regex.IsMatch(entry.ProtocolKey, @"^[A-Za-z0-9_.:\-]{1,64}$"))
                    return $"{role.Title}协议档位键须为 1–64 位字母、数字、点、冒号、下划线或短横线。";
                if (!string.IsNullOrEmpty(entry.ProtocolKey) && !keys.Add((entry.Role, entry.ProtocolKey))) return $"{role.Title}协议档位键重复。";
                if (entry.IsDefault && !entry.Enabled) return $"{role.Title}默认档必须启用。";
            }
            foreach (var role in SourceRangeRoles.All)
            {
                var enabled = Entries.Where(e => e.Role == role.Role && e.Enabled).ToArray();
                if (enabled.Length > 0 && enabled.Count(e => e.IsDefault) != 1) return $"请为{role.Title}指定一个启用的默认档。";
            }
            return "";
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or OverflowException) { return e.Message; }
    }
}

/// <summary>按具体源表驱动提供档位定义和版本，供配置和执行阶段共同使用。</summary>
public sealed record SourceRangeCapabilities(string Version, IReadOnlyList<SourceRangeDefinition> Definitions)
{
    private static readonly SourceRangeCapabilities Pending = new("pending", Array.Empty<SourceRangeDefinition>());
    private static readonly SourceRangeCapabilities Keithley = new(KeithleyCandidateRanges.Version, KeithleyCandidateRanges.All);

    public static SourceRangeCapabilities ForDriver(Type driverType)
        => driverType == typeof(Implements.Keithley2602B) ? Keithley : Pending;
}

/// <summary>尚未经过实机映射确认的业务候选量程，不能据此直接输出。</summary>
public static class KeithleyCandidateRanges
{
    public const string Version = "keithley-2602b-v1";
    public static IReadOnlyList<SourceRangeDefinition> All { get; } = Build();
    private static IReadOnlyList<SourceRangeDefinition> Build()
    {
        var current = new (decimal Value, string Unit)[] { (.1m,"uA"),(1m,"uA"),(10m,"uA"),(100m,"uA"),(1m,"mA"),(10m,"mA"),(100m,"mA"),(1m,"A"),(3m,"A") };
        var voltage = new[] { .1m, 1m, 6m, 10m, 40m };
        var result = new List<SourceRangeDefinition>();
        foreach (var role in SourceRangeRoles.All)
        {
            var values = role.Role == SourceRangeRole.Voltage ? voltage.Select(v => (Value:v,Unit:"V")) : current.AsEnumerable();
            foreach (var (value,unit) in values)
            {
                var suffix = value.ToString(System.Globalization.CultureInfo.InvariantCulture) + unit;
                result.Add(new($"keithley.2602b/{role.Role}/{suffix}", role.Role, value, unit, "legacy-"+suffix));
            }
        }
        return result.AsReadOnly();
    }
}
