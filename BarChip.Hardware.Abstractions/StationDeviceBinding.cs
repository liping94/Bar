namespace BarChip.Hardware.Abstractions;

/// <summary>工位内整台设备的引用；Key 不代表设备通道。</summary>
public sealed record StationDeviceBinding(Guid Id, string Key, string Alias, StationDeviceKinds Kind, Guid DeviceId);

/// <summary>一次租用中的设备需求；同类设备可通过不同 Key 同时申请。</summary>
public sealed record StationDeviceRequest(StationDeviceKinds Kind, string Key);

public static class StationDeviceKeys
{
    public const string SourceMeter = "smu1";
    public const string Spectrometer = "osa1";
    public const string MotionController = "motion1";

    public static bool IsDeviceKind(StationDeviceKinds kind) => kind is StationDeviceKinds.SourceMeter
        or StationDeviceKinds.Spectrometer or StationDeviceKinds.MotionController;

    public static string Normalize(string key)
    {
        key = key?.Trim() ?? "";
        if (key.Length is 0 or > 64 || key.Any(char.IsControl))
            throw new ArgumentException("设备 Key 须为 1–64 个字符，不能包含控制字符。", nameof(key));
        return key;
    }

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

