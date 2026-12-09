using System.Reflection;
using System.Text.RegularExpressions;
using BarChip.Hardware.Core.Interfaces;

namespace BarChip.Hardware.Core.Metadata;

/// <summary>
/// 统一读取型号连接声明并校验配置，不创建通信对象或打开设备。
/// </summary>
public static class InstrumentConnectionCapabilities
{
    /// <summary>读取具体型号自己的声明；不从其它型号继承连接能力。</summary>
    public static IReadOnlyList<InstrumentConnectionMode> GetSupportedModes(Type driverType)
    {
        ArgumentNullException.ThrowIfNull(driverType);
        var modes = driverType.GetCustomAttribute<HardwareModelAttribute>(false)?.SupportedConnectionModes
            ?? [];
        if (modes.Any(mode => !Enum.IsDefined(typeof(InstrumentConnectionMode), mode)))
            throw new InvalidOperationException($"型号 {driverType.Name} 声明了无效的连接方式。");
        return Array.AsReadOnly([.. modes.Distinct()]);
    }

    /// <summary>根据配置类型所代表的连接接口校验型号能力。</summary>
    public static void Validate(Type driverType, InstrumentOption options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var modes = GetSupportedModes(driverType);
        if (modes.Count == 0) return;
        var mode = options.ConnectionMode;
        if (!modes.Contains(mode))
            throw new ArgumentException($"型号 {driverType.Name} 不支持连接方式 {mode}。", nameof(options));
    }

    /// <summary>从完整 VISA 资源名识别接口，不解析资源别名。</summary>
    public static InstrumentConnectionMode GetVisaConnectionMode(string? resourceName)
    {
        // 仅识别明确的资源结构。未知别名不能当成某种已支持接口放行。
        var resource = resourceName?.Trim() ?? "";
        const RegexOptions flags = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        if (Regex.IsMatch(resource, @"\AASRL[0-9]+::INSTR\z", flags))
            return InstrumentConnectionMode.Serial;
        if (Regex.IsMatch(resource, @"\ATCPIP[0-9]*::[^:]+::[0-9]+::SOCKET\z", flags))
            return InstrumentConnectionMode.Tcp;
        if (Regex.IsMatch(resource, @"\AGPIB[0-9]*::[0-9]+(?:::[0-9]+)?::INSTR\z", flags))
            return InstrumentConnectionMode.Gpib;
        if (Regex.IsMatch(resource, @"\AUSB[0-9]*::[^:]+::[^:]+::[^:]+(?:::[^:]+)?::INSTR\z", flags))
            return InstrumentConnectionMode.UsbTmc;
        if (Regex.IsMatch(resource, @"\ATCPIP[0-9]*::[^:]+(?:::[^:]+)?::INSTR\z", flags))
            return InstrumentConnectionMode.Vxi11;
        throw new ArgumentException($"无法识别 VISA 资源的连接方式：{resource}。请提供完整资源名。", nameof(resourceName));
    }
}
