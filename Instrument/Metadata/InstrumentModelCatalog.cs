using System.Reflection;
using Instrument.Implements;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument.Metadata;

/// <summary>
/// 初始化 InstrumentModelAttribute 实例。
/// </summary>
/// <param name="id">稳定标识。</param>
/// <param name="displayName">显示名称。</param>
/// <param name="description">描述信息。</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class InstrumentModelAttribute(string id, string displayName, string description) : Attribute
{
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public string Id { get; } = id;
    /// <summary>
    /// 显示名称。
    /// </summary>
    public string DisplayName { get; } = displayName;
    /// <summary>
    /// 描述信息。
    /// </summary>
    public string Description { get; } = description;
    /// <summary>
    /// 型号能力描述类型。
    /// </summary>
    public Type? CapabilitiesType { get; set; }

    /// <summary>
    /// 型号支持的连接方式，加入型号目录时必须明确声明。
    /// </summary>
    public InstrumentConnectionMode[] SupportedConnectionModes { get; set; } = Array.Empty<InstrumentConnectionMode>();
}

/// <summary>
/// 通过元数据声明的仪器型号及驱动能力。
/// </summary>
/// <param name="Id">仪器型号的稳定标识。</param>
/// <param name="DisplayName">显示名称。</param>
/// <param name="Description">描述信息。</param>
/// <param name="DriverType">实现该型号的驱动类型。</param>
/// <param name="CapabilityVersion">型号能力定义版本。</param>
/// <param name="Ranges">范围集合。</param>
public sealed record InstrumentModelDescriptor(string Id, string DisplayName, string Description, Type DriverType,
    string CapabilityVersion, IReadOnlyList<SourceRangeDefinition> Ranges)
{
    /// <summary>
    /// 型号明确支持的连接方式。
    /// </summary>
    public IReadOnlyList<InstrumentConnectionMode> SupportedConnectionModes { get; init; } = Array.Empty<InstrumentConnectionMode>();

    /// <summary>
    /// 是否实现源表能力。
    /// </summary>
    public bool ImplementsSourceMeter => typeof(ISourceMeter).IsAssignableFrom(DriverType);
    /// <summary>
    /// 设备驱动的实现状态。
    /// </summary>
    public string ImplementationStatus => ImplementsSourceMeter ? "源表接口已实现" : "驱动待接入";
    /// <summary>
    /// 型号能力验证状态。
    /// </summary>
    public string CapabilityStatus => Ranges.Count == 0 ? "尚无档位定义，可先录入待验证配置" : "现有业务候选，通道与协议映射待验证";
}

/// <summary>
/// 只读取明确传入的驱动程序集；不构造仪器、不打开连接。异常保留为诊断。
/// </summary>
public sealed class InstrumentModelCatalog
{
    private static readonly Lazy<InstrumentModelCatalog> BuiltInCatalog = new(() => Discover(typeof(SourceMeter).Assembly));
    /// <summary>
    /// 是否为内置定义。
    /// </summary>
    public static InstrumentModelCatalog BuiltIn => BuiltInCatalog.Value;
    /// <summary>
    /// 可选测试型号。
    /// </summary>
    public IReadOnlyList<InstrumentModelDescriptor> Models { get; }
    /// <summary>
    /// 诊断信息集合。
    /// </summary>
    public IReadOnlyList<string> Diagnostics { get; }
    /// <summary>
    /// 初始化 InstrumentModelCatalog 实例。
    /// </summary>
    /// <param name="models">可选测试型号。</param>
    /// <param name="diagnostics">诊断信息集合。</param>
    private InstrumentModelCatalog(List<InstrumentModelDescriptor> models, List<string> diagnostics)
        => (Models, Diagnostics) = (models.AsReadOnly(), diagnostics.AsReadOnly());
    /// <summary>
    /// 按稳定型号 ID 查找设备能力描述。
    /// </summary>
    /// <param name="id">型号稳定标识。</param>
    /// <returns>匹配的设备型号描述；未找到时为 null。</returns>
    public InstrumentModelDescriptor? Find(string? id) => Models.FirstOrDefault(m =>
        string.Equals(m.Id, id?.Trim(), StringComparison.OrdinalIgnoreCase));
    /// <summary>
    /// 扫描类型元数据并收集可用定义。
    /// </summary>
    /// <param name="assemblies">用于发现动作的程序集。</param>
    /// <returns>通过元数据扫描建立的设备型号目录。</returns>
    public static InstrumentModelCatalog Discover(params Assembly[] assemblies)
    {
        var models = new List<InstrumentModelDescriptor>(); var diagnostics = new List<string>();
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
                var metadata = type.GetCustomAttribute<InstrumentModelAttribute>(false);
                if (metadata is null) continue;
                try
                {
                    if (type.IsAbstract || type.ContainsGenericParameters || !typeof(IInstrument).IsAssignableFrom(type))
                        throw new InvalidOperationException("型号特性必须标注在具体仪器类上。");
                    if (string.IsNullOrWhiteSpace(metadata.Id) || string.IsNullOrWhiteSpace(metadata.DisplayName))
                        throw new InvalidOperationException("型号 ID 和显示名不能为空。");
                    var connectionModes = InstrumentConnectionCapabilities.GetSupportedModes(type);
                    if (connectionModes.Count == 0) throw new InvalidOperationException("型号必须声明支持的连接方式。");
                    if (names.Contains(metadata.Id.Trim())) throw new InvalidOperationException("型号 ID 重复。");
                    ISourceRangeCapabilities? capabilities = null;
                    if (metadata.CapabilitiesType is { } provider)
                    {
                        if (!typeof(ISourceRangeCapabilities).IsAssignableFrom(provider) || provider.IsAbstract)
                            throw new InvalidOperationException("能力提供器类型无效。");
                        capabilities = (ISourceRangeCapabilities)Activator.CreateInstance(provider)!;
                        if (capabilities.Ranges.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != capabilities.Ranges.Count)
                            throw new InvalidOperationException("型号能力包含重复 RangeId。");
                        foreach (var range in capabilities.Ranges) { if (range.Value <= 0m) throw new InvalidOperationException("型号量程必须大于 0。"); _ = range.BaseValue; }
                    }
                    models.Add(new(metadata.Id.Trim(), metadata.DisplayName.Trim(), metadata.Description, type,
                        capabilities?.Version ?? "pending",
                        Array.AsReadOnly(capabilities?.Ranges.ToArray() ?? Array.Empty<SourceRangeDefinition>()))
                    {
                        SupportedConnectionModes = connectionModes
                    });
                    names.Add(metadata.Id.Trim());
                }
                catch (Exception ex) { diagnostics.Add($"{type.FullName}：{ex.Message}"); }
            }
        }
        return new(models, diagnostics);
    }
}
