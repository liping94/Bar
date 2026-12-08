using System.Reflection;
using BarChip.Hardware.Abstractions;
using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using BarChip.Switches.Interfaces;
using Instrument.Implements;
using Instrument.Interfaces;
using Spectrometer.Interfaces;

namespace BarChip.Hardware;

/// <summary>
/// 通过特性发现的设备型号及驱动信息。
/// </summary>
/// <param name="Id">设备型号的稳定标识。</param>
/// <param name="DisplayName">显示名称。</param>
/// <param name="DriverType">实现该型号的驱动类型。</param>
public sealed record HardwareModelDescriptor(string Id, string DisplayName, Type DriverType)
{
    /// <summary>
    /// 型号明确支持的连接方式。
    /// </summary>
    public IReadOnlyList<InstrumentConnectionMode> SupportedConnectionModes { get; init; } = Array.Empty<InstrumentConnectionMode>();

    /// <summary>源表型号声明的物理通道数；未知时为 null。</summary>
    public int? PhysicalChannelCount { get; init; }

    /// <summary>由具体驱动实现的接口确定类别。</summary>
    public bool Supports(StationDeviceKinds kind) => HardwareModelCatalog.DriverContract(kind)?.IsAssignableFrom(DriverType) == true;
}

/// <summary>
/// 只读取明确传入的驱动程序集；不构造仪器、不打开连接。异常保留为诊断。
/// </summary>
public sealed class HardwareModelCatalog
{
    private static readonly IReadOnlyDictionary<StationDeviceKinds, Type> DriverContracts =
        new Dictionary<StationDeviceKinds, Type>
        {
            [StationDeviceKinds.SourceMeter] = typeof(ISourceMeter),
            [StationDeviceKinds.Spectrometer] = typeof(ISpectrometer),
            [StationDeviceKinds.OpticalSwitch] = typeof(IOpticalSwitch),
            [StationDeviceKinds.ElectricalSwitch] = typeof(IElectricalSwitch),
            [StationDeviceKinds.DigitalMultimeter] = typeof(IDigitalMultimeter)
        };

    private static readonly Lazy<HardwareModelCatalog> BuiltInCatalog = new(() =>
        Discover(typeof(SourceMeter).Assembly, typeof(ISpectrometer).Assembly, typeof(IOpticalSwitch).Assembly));

    internal static IEnumerable<StationDeviceKinds> DriverKinds => DriverContracts.Keys;
    internal static Type? DriverContract(StationDeviceKinds kind) => DriverContracts.GetValueOrDefault(kind);
    /// <summary>
    /// 应用内置驱动的型号目录。
    /// </summary>
    public static HardwareModelCatalog BuiltIn => BuiltInCatalog.Value;
    /// <summary>
    /// 已发现并通过验证的型号。
    /// </summary>
    public IReadOnlyList<HardwareModelDescriptor> Models { get; }
    /// <summary>
    /// 诊断信息集合。
    /// </summary>
    public IReadOnlyList<string> Diagnostics { get; }
    /// <summary>
    /// 初始化 HardwareModelCatalog 实例。
    /// </summary>
    /// <param name="models">已通过验证的型号。</param>
    /// <param name="diagnostics">诊断信息集合。</param>
    private HardwareModelCatalog(List<HardwareModelDescriptor> models, List<string> diagnostics)
        => (Models, Diagnostics) = (models.AsReadOnly(), diagnostics.AsReadOnly());
    /// <summary>
    /// 按稳定型号 ID 查找设备能力描述。
    /// </summary>
    /// <param name="id">型号稳定标识。</param>
    /// <returns>匹配的设备型号描述；未找到时为 null。</returns>
    public HardwareModelDescriptor? Find(string? id) => Models.FirstOrDefault(m =>
        string.Equals(m.Id, id?.Trim(), StringComparison.OrdinalIgnoreCase));
    public HardwareModelDescriptor? Find(string? id, StationDeviceKinds kind)
        => Find(id) is { } model && model.Supports(kind) ? model : null;

    public IReadOnlyList<HardwareModelDescriptor> ForKind(StationDeviceKinds kind)
        => Models.Where(model => model.Supports(kind)).ToArray();

    /// <summary>
    /// 扫描类型元数据并收集可用定义。
    /// </summary>
    /// <param name="assemblies">用于发现仪器型号的程序集。</param>
    /// <returns>通过元数据扫描建立的设备型号目录。</returns>
    public static HardwareModelCatalog Discover(params Assembly[] assemblies)
    {
        var models = new List<HardwareModelDescriptor>();
        var diagnostics = new List<string>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var assembly in assemblies.Distinct())
        {
            IEnumerable<Type> types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types.OfType<Type>();
                diagnostics.AddRange(ex.LoaderExceptions.OfType<Exception>().Select(e => $"{assembly.GetName().Name}：{e.Message}"));
            }
            foreach (var type in types.OrderBy(t => t.FullName))
            {
                try
                {
                    var metadata = type.GetCustomAttribute<HardwareModelAttribute>(false);
                    if (metadata is null) continue;
                    if (type.IsAbstract || type.ContainsGenericParameters
                        || !DriverContracts.Values.Any(contract => contract.IsAssignableFrom(type)))
                        throw new InvalidOperationException("型号必须标注在实现受支持设备接口的具体驱动上。");
                    // 扫描阶段只验证构造约定，运行时首次租用才创建驱动。
                    if (type.GetConstructor(BindingFlags.Public | BindingFlags.Instance | BindingFlags.ExactBinding,
                            binder: null, types: new[] { typeof(InstrumentOption) }, modifiers: null) is null)
                        throw new InvalidOperationException("驱动必须提供公共的 InstrumentOption 构造函数。");
                    if (string.IsNullOrWhiteSpace(metadata.Id) || string.IsNullOrWhiteSpace(metadata.DisplayName))
                        throw new InvalidOperationException("型号 ID 和显示名不能为空。");
                    var connectionModes = InstrumentConnectionCapabilities.GetSupportedModes(type);
                    if (connectionModes.Count == 0) throw new InvalidOperationException("型号必须声明支持的连接方式。");
                    var channelCount = metadata.PhysicalChannelCount;
                    if (channelCount < 0 || (channelCount > 0 && !typeof(ISourceMeter).IsAssignableFrom(type)))
                        throw new InvalidOperationException("仅源表型号可声明物理通道数，且须为正整数。");
                    var id = metadata.Id.Trim();
                    if (!names.Add(id)) throw new InvalidOperationException("型号 ID 重复。");
                    models.Add(new(id, metadata.DisplayName.Trim(), type)
                    {
                        SupportedConnectionModes = connectionModes,
                        PhysicalChannelCount = channelCount > 0 ? channelCount : null
                    });
                }
                catch (Exception ex) { diagnostics.Add($"{type.FullName}：{ex.Message}"); }
            }
        }
        return new(models, diagnostics);
    }
}
