using BarChip.Hardware;
using BarChip.Hardware.Core.Interfaces;

namespace BarChip.View.Models;

/// <summary>
/// 页面候选、保存和连接共用的接口规则。自动发现的设备读取型号声明。
/// </summary>
public static class HardwareConnectionRules
{
    private static readonly IReadOnlyList<HardwareConnectionMode> SpectrometerDefaults =
        Array.AsReadOnly(new[] { HardwareConnectionMode.Lan, HardwareConnectionMode.Gpib, HardwareConnectionMode.Vxi11 });
    private static readonly IReadOnlyList<HardwareConnectionMode> MotionDefaults =
        Array.AsReadOnly(new[] { HardwareConnectionMode.Lan });

    /// <summary>获得当前设备的可选连接方式，不修改它已经保存的选择。</summary>
    public static IReadOnlyList<HardwareConnectionMode> GetSupportedModes(HardwareInfo info)
    {
        if (info.Kind.UsesModelCatalog())
        {
            var descriptor = HardwareModelCatalog.BuiltIn.Find(info.ModelId, info.Kind.ToStationKind());
            if (descriptor?.SupportedConnectionModes is { Count: > 0 } modes)
                return Array.AsReadOnly(modes.Select(ToHardwareMode).ToArray());
            return Array.Empty<HardwareConnectionMode>();
        }
        return info.Kind switch
        {
            HardwareKind.Spectrometer => SpectrometerDefaults,
            HardwareKind.MotionController => MotionDefaults,
            _ => Array.Empty<HardwareConnectionMode>()
        };
    }

    /// <summary>页面草稿和连接工厂使用同一判断，避免只限制界面。</summary>
    public static string Validate(HardwareInfo info)
    {
        if (info.Kind.UsesModelCatalog() && HardwareModelCatalog.BuiltIn.Find(info.ModelId, info.Kind.ToStationKind()) is null)
            return Language.LangService.Instance.GetValue("UiChooseRegisteredHardwareModel");
        return GetSupportedModes(info).Contains(info.ConnectionMode)
            ? ""
            : Language.LangService.Instance.Format("UiConnection0IsUnsupportedByThisDeviceModelOr", Title(info.ConnectionMode));
    }

    /// <summary>获取连接方式标题。</summary>
    public static string Title(HardwareConnectionMode mode) => mode switch
    {
        HardwareConnectionMode.Lan => Language.LangService.Instance.GetValue("UiLAN"),
        HardwareConnectionMode.Serial => Language.LangService.Instance.GetValue("UiSerialCOM"),
        HardwareConnectionMode.Gpib => "GPIB",
        HardwareConnectionMode.Vxi11 => "VXI-11",
        _ => Language.LangService.Instance.GetValue("UiUnknownConnection")
    };

    private static HardwareConnectionMode ToHardwareMode(InstrumentConnectionMode mode) => mode switch
    {
        InstrumentConnectionMode.Tcp => HardwareConnectionMode.Lan,
        InstrumentConnectionMode.Serial => HardwareConnectionMode.Serial,
        InstrumentConnectionMode.Gpib => HardwareConnectionMode.Gpib,
        InstrumentConnectionMode.Vxi11 => HardwareConnectionMode.Vxi11,
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    /// <summary>把页面选项转换为运行时连接接口；不依赖枚举数值相同。</summary>
    public static InstrumentConnectionMode ToInstrumentMode(HardwareConnectionMode mode) => mode switch
    {
        HardwareConnectionMode.Lan => InstrumentConnectionMode.Tcp,
        HardwareConnectionMode.Serial => InstrumentConnectionMode.Serial,
        HardwareConnectionMode.Gpib => InstrumentConnectionMode.Gpib,
        HardwareConnectionMode.Vxi11 => InstrumentConnectionMode.Vxi11,
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };
}
