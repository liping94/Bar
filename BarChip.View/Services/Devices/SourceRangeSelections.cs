using BarChip.Hardware.Abstractions;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.Hardware;
using Instrument.Models;
using Instrument.Units;
using BarChip.Common.Models.Conditions;

namespace BarChip.View.Services.Devices;

public static class SourceRangeSelections
{
    /// <summary>
    /// 解析工位所绑定的源表设备。
    /// </summary>
    /// <param name="hardware">硬件访问服务。</param>
    /// <param name="binding">工位用途所绑定的源表。</param>
    /// <returns>工位绑定的源表配置；未找到时为 null。</returns>
    public static HardwareInfo? Device(HardwareService? hardware, StationDeviceBinding? binding) =>
        binding is null ? null : hardware?.Devices.SingleOrDefault(d => d.Id == binding.DeviceId && d.Kind == HardwareKind.SourceMeter);
    /// <summary>
    /// 解析源表的型号能力定义。
    /// </summary>
    /// <param name="device">设备配置。</param>
    /// <returns>匹配的设备型号描述；未找到时为 null。</returns>
    public static HardwareModelDescriptor? Model(HardwareInfo? device) => device is null ? null :
        HardwareModelCatalog.BuiltIn.Find(device.ModelId, StationDeviceKinds.SourceMeter);
    /// <summary>
    /// 取得当前角色实际可用的档位。
    /// </summary>
    /// <param name="device">设备配置。</param>
    /// <returns>可保存的源表档位配置集合。</returns>
    public static IReadOnlyList<ConfiguredSourceRange> Effective(HardwareInfo device)
    {
        if (device.SourceRanges is { } profile) return profile.Entries;
        // 未单独配置时读取型号候选；候选的协议验证状态由驱动声明。
        var model = Model(device);
        return model is null ? Array.Empty<ConfiguredSourceRange>()
            : SourceRangeCapabilities.ForDriver(model.DriverType).Definitions.Select(ConfiguredSourceRange.From).ToArray();
    }
    /// <summary>
    /// 创建用于界面选择的档位项。
    /// </summary>
    /// <param name="range">档位或数值范围。</param>
    /// <param name="device">设备配置。</param>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <returns>界面可选择的源表档位引用。</returns>
    public static InstrumentRange Choice(ConfiguredSourceRange range, HardwareInfo device, string key)
    {
        var model = Model(device);
        var capabilityVersion = model is null ? null : SourceRangeCapabilities.ForDriver(model.DriverType).Version;
        return new((double)range.Value, UnitCatalog.Parse(range.UnitCode).Symbol)
        {
            RangeId = range.Id, ModelId = model?.Id, CapabilityVersion = device.SourceRanges?.CapabilityVersion ?? capabilityVersion,
            DeviceKey = key, SourceDeviceId = device.Id, ExactValue = range.Value
        };
    }
    /// <summary>
    /// 生成当前条件可选的档位列表。
    /// </summary>
    /// <param name="device">设备配置。</param>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="role">档位所属的物理量角色。</param>
    /// <returns>界面可选择的源表档位引用集合。</returns>
    public static IReadOnlyList<InstrumentRange> Choices(HardwareInfo? device, string key, SourceRangeRole role) =>
        device is null ? Array.Empty<InstrumentRange>() : Effective(device).Where(r => r.Enabled && r.Role == role)
            .OrderBy(r => UnitCatalog.ParseValue(r.Value, r.UnitCode, SourceRangeRoles.Get(role).Quantity).BaseValue).Select(r => Choice(r,device,key)).ToArray();

    /// <summary>
    /// 同一台表优先保留稳定档位，再按物理量匹配；换表后清空旧选择。
    /// </summary>
    /// <param name="device">设备配置。</param>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="role">档位所属的物理量角色。</param>
    /// <param name="previous">上一个对象或状态。</param>
    /// <returns>匹配的档位引用；没有可用档位时为 null。</returns>
    public static InstrumentRange? Reconcile(HardwareInfo? device, string key, SourceRangeRole role, InstrumentRange? previous)
    {
        if (device is null || previous?.SourceDeviceId != device.Id) return null;
        var ranges = Effective(device).Where(r => r.Enabled && r.Role == role).ToArray();
        var selected = previous.ModelId == Model(device)?.Id
            ? ranges.SingleOrDefault(r => r.Id == previous.RangeId) : null;
        if (selected is null)
        {
            var value = previous with { RangeId = null };
            var equivalent = ranges.Where(r => Matches(value, Choice(r, device, key))).ToArray();
            if (equivalent.Length == 1) selected = equivalent[0];
        }
        selected ??= ranges.SingleOrDefault(r => r.IsDefault);
        return selected is null ? null : Choice(selected, device, key);
    }
    /// <summary>
    /// 判断当前档位引用是否匹配目标定义。
    /// </summary>
    /// <param name="previous">上一个对象或状态。</param>
    /// <param name="candidate">待验证的档位引用。</param>
    /// <returns>当前档位引用是否匹配目标定义。</returns>
    public static bool Matches(InstrumentRange previous, InstrumentRange candidate)
    {
        if (previous.SourceDeviceId is { } deviceId && candidate.SourceDeviceId != deviceId) return false;
        if (!string.IsNullOrWhiteSpace(previous.RangeId) &&
            (previous.RangeId != candidate.RangeId || previous.ModelId != candidate.ModelId || previous.DeviceKey != candidate.DeviceKey
                || previous.CapabilityVersion != candidate.CapabilityVersion)) return false;
        try
        {
            var oldUnit = UnitCatalog.Parse(previous.Unit); var nextUnit = UnitCatalog.Parse(candidate.Unit);
            return oldUnit.Quantity == nextUnit.Quantity && new PhysicalValue(previous.DecimalValue, oldUnit.Id).BaseValue == new PhysicalValue(candidate.DecimalValue,nextUnit.Id).BaseValue;
        }
        catch (Exception e) when (e is ArgumentException or OverflowException) { return false; }
    }
    /// <summary>
    /// 检查配置的内容和引用是否有效。
    /// </summary>
    /// <param name="device">设备配置。</param>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="role">档位所属的物理量角色。</param>
    /// <param name="selection">当前选择。</param>
    /// <param name="requireVerified">是否要求档位已通过驱动验证。</param>
    /// <returns>首个无效配置的说明；通过验证时为空文本。</returns>
    public static string Validate(HardwareInfo? device, string key, SourceRangeRole role, InstrumentRange? selection, bool requireVerified = false)
    {
        if (device is null) return Language.LangService.Instance.Format("UiDeviceKey0IsNotBoundToAnAvailable", key);
        if (selection is null) return Language.LangService.Instance.Format("Ui0IsNotSelected", SourceRangeRoles.Get(role).Title);
        var matches = Effective(device).Where(r => r.Role == role && r.Enabled && Matches(selection,Choice(r,device,key))).ToArray();
        if (matches.Length != 1) return Language.LangService.Instance.Format("Ui0PreviousSelection1IsUnavailableSelectAgain", SourceRangeRoles.Get(role).Title, selection.DisplayText);
        if (requireVerified)
        {
            var model = Model(device);
            var capabilities = model is null ? null : SourceRangeCapabilities.ForDriver(model.DriverType);
            var definition = capabilities?.Definitions.SingleOrDefault(r => r.Id == matches[0].Id && r.Role == role && r.Verified);
            if (capabilities is null || (device.SourceRanges?.CapabilityVersion ?? capabilities.Version) != capabilities.Version
                || definition is null || string.IsNullOrWhiteSpace(definition.ProtocolKey) || definition.ProtocolKey != matches[0].ProtocolKey ||
                definition.BaseValue != UnitCatalog.ParseValue(matches[0].Value,matches[0].UnitCode,SourceRangeRoles.Get(role).Quantity).BaseValue)
                return Language.LangService.Instance.Format("Ui0UnavailableForMeasurement", SourceRangeRoles.Get(role).Title);
        }
        return "";
    }
    /// <summary>
    /// 枚举当前配置中的档位引用。
    /// </summary>
    /// <param name="station">工位。</param>
    /// <returns>条件中各档位的设备键、角色、当前引用及说明。</returns>
    public static IEnumerable<(string Key, SourceRangeRole Role, InstrumentRange? Selection, string Title)> Enumerate(StationCondition station)
    {
        var ld = station.FindSource(StationSourceRole.LdOutput)?.Binding.Key;
        var eaKey = station.FindSource(StationSourceRole.EaOutput)?.Binding.Key;
        var soaKey = station.FindSource(StationSourceRole.SoaOutput)?.Binding.Key;
        foreach (var (liv, index) in station.LivConditions.Select((condition, position) => (condition, position + 1)))
        {
            var title = $"LIV {index}";
            if (ld is not null)
            {
                yield return (ld, SourceRangeRole.Current, liv.CurrentRange, $"{title} · {Language.LangService.Instance.GetValue("UiLIVCurrent")}");
                yield return (ld, SourceRangeRole.Voltage, liv.VoltageRange, $"{title} · {Language.LangService.Instance.GetValue("UiLIVVoltage")}");
            }
            if (station.FindSource(GetLivSourceRole(SourceRangeRole.Power)) is { } front)
                yield return (front.Binding.Key, SourceRangeRole.Power, liv.PowerRange, $"{title} · {Language.LangService.Instance.GetValue("UiLIVPower")}");
            if (station.FindSource(GetLivSourceRole(SourceRangeRole.Backlight)) is { } back)
                yield return (back.Binding.Key, SourceRangeRole.Backlight, liv.BacklightRange, $"{title} · {Language.LangService.Instance.GetValue("UiLIVBackPower")}");
        }
        if (soaKey is not null)
            foreach (var (soa, index) in station.SoaConditions.Select((condition, position) => (condition, position + 1)))
                yield return (soaKey, SourceRangeRole.Current, soa.CurrentRange, $"SOA {index}");
        if (eaKey is not null)
            foreach (var (ea, index) in station.EaConditions.Select((condition, position) => (condition, position + 1)))
                yield return (eaKey, SourceRangeRole.Current, ea.CurrentRangeSelection, $"EA {index}");
        if (station.FindSource(GetLivSourceRole(SourceRangeRole.Power)) is { } powerSource)
            yield return (powerSource.Binding.Key, SourceRangeRole.Power, station.DivergenceCondition.PowerRange,
                Language.LangService.Instance.GetValue("TsvMenuDivergence"));
        if (ld is not null && station.IrVrCondition is { } irvr)
        {
            yield return (ld, SourceRangeRole.Current, irvr.IrScan.CurrentRange, "Ir-LD");
            yield return (ld, SourceRangeRole.Current, irvr.VrScan.CurrentRange, "Vr-LD");
            yield return (ld, SourceRangeRole.Voltage, irvr.VrScan.VoltageRange, "Vr-LD");
        }
    }

    /// <summary>探测电流档位跟随各自的测量源表，电流和电压档位跟随 LD 输出源表。</summary>
    internal static StationSourceRole GetLivSourceRole(SourceRangeRole role) => role switch
    {
        SourceRangeRole.Power => StationSourceRole.FrontMeasurement,
        SourceRangeRole.Backlight => StationSourceRole.BackMeasurement,
        _ => StationSourceRole.LdOutput
    };
}
