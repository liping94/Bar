namespace BarChip.Hardware.Abstractions;

/// <summary>
/// 工位内整台设备的引用；Key 不代表设备通道。
/// </summary>
/// <param name="Id">稳定标识。</param>
/// <param name="Key">用于查找或绑定的键。</param>
/// <param name="Alias">用户自定义别名。</param>
/// <param name="Kind">种类。</param>
/// <param name="DeviceId">设备配置标识。</param>
public sealed record StationDeviceBinding(Guid Id, string Key, string Alias, StationDeviceKinds Kind, Guid DeviceId);

/// <summary>
/// 一次租用中的设备需求；同类设备可通过不同 Key 同时申请。
/// </summary>
/// <param name="Kind">种类。</param>
/// <param name="Key">用于查找或绑定的键。</param>
public sealed record StationDeviceRequest(StationDeviceKinds Kind, string Key)
{
    /// <summary>
    /// 需要配置档位的测量在这里传入冻结的选择；未验证的量程会在获取驱动之前失败。
    /// </summary>
    public IReadOnlyList<Instrument.Models.SourceRangeRequest> Ranges { get; init; } = Array.Empty<Instrument.Models.SourceRangeRequest>();
}

public static class StationDeviceKeys
{
    public const string SourceMeter = "smu1";
    public const string Spectrometer = "osa1";
    public const string MotionController = "motion1";

    /// <summary>
    /// 判断绑定是否属于指定设备类型。
    /// </summary>
    /// <param name="kind">种类。</param>
    /// <returns>绑定是否属于指定设备类型的判断结果。</returns>
    public static bool IsDeviceKind(StationDeviceKinds kind) => kind is StationDeviceKinds.SourceMeter
        or StationDeviceKinds.Spectrometer or StationDeviceKinds.MotionController;

    /// <summary>
    /// 补齐缺省字段并规范化配置结构。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <returns>规范化后的配置键。</returns>
    public static string Normalize(string key)
    {
        key = key?.Trim() ?? "";
        if (key.Length is 0 or > 64 || key.Any(char.IsControl))
            throw new ArgumentException("设备 Key 须为 1–64 个字符，不能包含控制字符。", nameof(key));
        return key;
    }

    /// <summary>
    /// 将旧版设备绑定转换为统一绑定结构。
    /// </summary>
    /// <param name="source">数据来源。</param>
    /// <param name="spectrum">光谱测量点标识。</param>
    /// <param name="motion">运动控制客户端。</param>
    /// <returns>工位设备绑定配置集合。</returns>
    public static IReadOnlyList<StationDeviceBinding> FromLegacy(Guid? source, Guid? spectrum, Guid? motion)
    {
        var result = new List<StationDeviceBinding>();
        void Add(Guid? id, string key, string alias, StationDeviceKinds kind)
        {
            if (id is { } value && value != Guid.Empty) result.Add(new(value, key, alias, kind, value));
        }
        Add(source, SourceMeter, "源表", StationDeviceKinds.SourceMeter);
        Add(spectrum, Spectrometer, "光谱仪", StationDeviceKinds.Spectrometer);
        Add(motion, MotionController, "运动控制", StationDeviceKinds.MotionController);
        return result;
    }

    /// <summary>
    /// 检查配置的内容和引用是否有效。
    /// </summary>
    /// <param name="bindings">绑定集合。</param>
    public static void Validate(IEnumerable<StationDeviceBinding> bindings)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var ids = new HashSet<Guid>();
        var devices = new HashSet<Guid>();
        foreach (var binding in bindings)
        {
            if (binding is null) throw new ArgumentException("工位设备配置包含空项。");
            var key = Normalize(binding.Key);
            if (!keys.Add(key)) throw new ArgumentException($"工位设备 Key“{key}”重复（区分大小写）。");
            if (binding.Id == Guid.Empty || !ids.Add(binding.Id)) throw new ArgumentException($"Key“{key}”的记录 ID 为空或重复。");
            if (!IsDeviceKind(binding.Kind)) throw new ArgumentException($"Key“{key}”的设备类型无效。");
            if (binding.DeviceId == Guid.Empty || !devices.Add(binding.DeviceId))
                throw new ArgumentException($"Key“{key}”的实际设备为空或在本工位重复配置。");
        }
    }
}

