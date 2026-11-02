using System.Linq.Expressions;
using System.Reflection;
using BarChip.Hardware.Abstractions;
using Instrument.Interfaces;
using Instrument.Metadata;
using Spectrometer.Interfaces;

namespace BarChip.Hardware;

/// <summary>
/// 从型号目录自动注册源表工厂；其它设备可显式注册，不通过试发命令猜测型号。
/// </summary>
public sealed class HardwareDriverRegistry : IHardwareDriverFactory
{
    private readonly object _sync = new();
    private readonly Dictionary<(StationDeviceKinds, string), Func<HardwareDriverContext, CancellationToken, ValueTask<object>>> _factories = new();

    /// <summary>
    /// 扫描内置型号目录，创建包含全部源表工厂的注册表；此时不会创建驱动或打开连接。
    /// </summary>
    /// <returns>包含内置驱动工厂的注册表。</returns>
    public static HardwareDriverRegistry CreateBuiltIn()
    {
        var registry = new HardwareDriverRegistry();
        registry.RegisterSourceMeters(InstrumentModelCatalog.BuiltIn);
        return registry;
    }

    /// <summary>
    /// 按特性扫描结果注册源表工厂。扩展程序集可先通过 InstrumentModelCatalog.Discover 建立目录。
    /// </summary>
    /// <param name="catalog">已扫描并校验的仪器型号目录。</param>
    public void RegisterSourceMeters(InstrumentModelCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        foreach (var model in catalog.Models.Where(model => model.ImplementsSourceMeter))
        {
            var constructor = model.DriverType.GetConstructor(
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.ExactBinding,
                binder: null, types: new[] { typeof(InstrumentOption) }, modifiers: null)
                ?? throw new InvalidOperationException(
                    $"源表型号“{model.Id}”的驱动 {model.DriverType.FullName} 必须提供公共的 InstrumentOption 构造函数。");

            // 只编译构造委托，不在扫描/注册时实例化。直接调用委托也能保留构造函数的原始异常。
            var option = Expression.Parameter(typeof(InstrumentOption), "option");
            var create = Expression.Lambda<Func<InstrumentOption, ISourceMeter>>(
                Expression.New(constructor, option), option).Compile();

            // 运行时首次申请设备时才创建驱动，并复用该设备已经打开的借用连接。
            RegisterSourceMeter(model.Id, (context, _) => new ValueTask<ISourceMeter>(
                create(new BorrowedInstrumentOption(context.Connection, context.ConnectionMode))));
        }
    }

    /// <summary>
    /// 注册源表接口。
    /// </summary>
    /// <param name="model">型号或编辑模型。</param>
    /// <param name="factory">实例工厂。</param>
    public void RegisterSourceMeter(string model, Func<HardwareDriverContext, CancellationToken, ValueTask<ISourceMeter>> factory)
        => Register(StationDeviceKinds.SourceMeter, model, factory);

    /// <summary>
    /// 注册光谱仪接口。
    /// </summary>
    /// <param name="model">型号或编辑模型。</param>
    /// <param name="factory">实例工厂。</param>
    public void RegisterSpectrometer(string model, Func<HardwareDriverContext, CancellationToken, ValueTask<ISpectrometer>> factory)
        => Register(StationDeviceKinds.Spectrometer, model, factory);

    /// <summary>
    /// 按设备种类和型号登记驱动工厂。
    /// </summary>
    /// <param name="kind">种类。</param>
    /// <param name="model">型号或编辑模型。</param>
    /// <param name="factory">实例工厂。</param>
    private void Register<T>(StationDeviceKinds kind, string model, Func<HardwareDriverContext, CancellationToken, ValueTask<T>> factory)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(factory);
        lock (_sync)
            if (!_factories.TryAdd((kind, Normalize(model)), async (context, token) =>
                await factory(context, token).ConfigureAwait(false) ?? throw new InvalidOperationException("驱动工厂返回了空实例。")))
                throw new InvalidOperationException($"驱动重复注册：{kind} / {model}。");
    }

    /// <summary>
    /// 判断驱动是否支持指定设备型号。
    /// </summary>
    /// <param name="kind">种类。</param>
    /// <param name="model">型号或编辑模型。</param>
    /// <returns>驱动是否支持指定设备型号的判断结果。</returns>
    public bool Supports(StationDeviceKinds kind, string model)
    {
        lock (_sync) return _factories.ContainsKey((kind, Normalize(model)));
    }

    /// <summary>
    /// 根据输入配置创建实例。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>根据设备种类和型号创建的驱动实例。</returns>
    public ValueTask<object> CreateAsync(HardwareDriverContext context, CancellationToken cancellationToken)
    {
        Func<HardwareDriverContext, CancellationToken, ValueTask<object>> factory;
        lock (_sync)
            if (!_factories.TryGetValue((context.Device.Kind, Normalize(context.Device.Model)), out factory!))
                throw new NotSupportedException($"设备“{context.Device.Name}”型号“{context.Device.Model}”尚未注册测量驱动。");
        cancellationToken.ThrowIfCancellationRequested();
        return factory(context, cancellationToken);
    }

    /// <summary>
    /// 补齐缺省字段并规范化配置结构。
    /// </summary>
    /// <param name="model">型号或编辑模型。</param>
    /// <returns>规范化后的配置键。</returns>
    private static string Normalize(string model)
        => string.IsNullOrWhiteSpace(model) ? "" : model.Trim().ToUpperInvariant();
}
