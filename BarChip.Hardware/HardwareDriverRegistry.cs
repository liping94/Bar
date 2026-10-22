using BarChip.Hardware.Abstractions;
using Instrument.Implements;
using Instrument.Interfaces;
using Spectrometer.Interfaces;

namespace BarChip.Hardware;

/// <summary>按类型和型号显式注册，不通过试发命令猜测型号。</summary>
public sealed class HardwareDriverRegistry : IHardwareDriverFactory
{
    private readonly object _sync = new();
    private readonly Dictionary<(StationDeviceKinds, string), Func<HardwareDriverContext, CancellationToken, ValueTask<object>>> _factories = new();

    public static HardwareDriverRegistry CreateBuiltIn()
    {
        var registry = new HardwareDriverRegistry();
        foreach (var model in new[] { "Keithley 2602B", "Keithley2602B", "2602B" })
            registry.RegisterSourceMeter(model, (context, _) =>
                new ValueTask<ISourceMeter>(new Keithley2602B(context.Connection)));
        return registry;
    }

    public void RegisterSourceMeter(string model, Func<HardwareDriverContext, CancellationToken, ValueTask<ISourceMeter>> factory)
        => Register(StationDeviceKinds.SourceMeter, model, factory);

    public void RegisterSpectrometer(string model, Func<HardwareDriverContext, CancellationToken, ValueTask<ISpectrometer>> factory)
        => Register(StationDeviceKinds.Spectrometer, model, factory);

    private void Register<T>(StationDeviceKinds kind, string model, Func<HardwareDriverContext, CancellationToken, ValueTask<T>> factory)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(factory);
        lock (_sync)
            if (!_factories.TryAdd((kind, Normalize(model)), async (context, token) =>
                await factory(context, token).ConfigureAwait(false) ?? throw new InvalidOperationException("驱动工厂返回了空实例。")))
                throw new InvalidOperationException($"驱动重复注册：{kind} / {model}。");
    }

    public bool Supports(StationDeviceKinds kind, string model)
    {
        lock (_sync) return _factories.ContainsKey((kind, Normalize(model)));
    }

    public ValueTask<object> CreateAsync(HardwareDriverContext context, CancellationToken cancellationToken)
    {
        Func<HardwareDriverContext, CancellationToken, ValueTask<object>> factory;
        lock (_sync)
            if (!_factories.TryGetValue((context.Device.Kind, Normalize(context.Device.Model)), out factory!))
                throw new NotSupportedException($"设备“{context.Device.Name}”型号“{context.Device.Model}”尚未注册测量驱动。");
        cancellationToken.ThrowIfCancellationRequested();
        return factory(context, cancellationToken);
    }

    private static string Normalize(string model)
        => string.IsNullOrWhiteSpace(model) ? "" : model.Trim().ToUpperInvariant();
}
