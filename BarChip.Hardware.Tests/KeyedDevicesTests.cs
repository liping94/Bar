using BarChip.Hardware.Abstractions;

namespace BarChip.Hardware.Tests;

internal static partial class Program
{
    private static async Task KeyedDevices()
    {
        using var service = new HardwareRuntimeService(Registry());
        var first = Source(Guid.Parse("00000000-0000-0000-0000-000000000001"));
        var second = Source(Guid.Parse("00000000-0000-0000-0000-000000000002"));
        var spectrum = Spectrum();
        Attach(service, first); Attach(service, second); Attach(service, spectrum);
        var requests = new Dictionary<string, HardwareDevice> { ["smu2"] = second, ["smu1"] = first, ["osa1"] = spectrum };
        IStationDevicesLease disposed;
        using (var devices = await service.AcquireAsync(new object(), requests))
        {
            disposed = devices;
            Assert(!ReferenceEquals(devices.GetSourceMeter("smu1"), devices.GetSourceMeter("smu2")), "两台同类设备返回了同一实例");
            Assert(ReferenceEquals(devices.GetSourceMeter("smu1"), devices.GetSourceMeter(" smu1 ")), "Key 规范化不一致");
            await Throws<InvalidOperationException>(() => { _ = devices.SourceMeter; return Task.CompletedTask; }, "多台");
            await Throws<InvalidOperationException>(() => { devices.GetSourceMeter("SMU1"); return Task.CompletedTask; }, "未申请");
            await Throws<InvalidOperationException>(() => { devices.GetSourceMeter("osa1"); return Task.CompletedTask; }, "不是");
            await Throws<InvalidOperationException>(() => { devices.GetSourceMeter("other"); return Task.CompletedTask; }, "未申请");
            Assert(service.IsInUse(first.Id) && service.IsInUse(second.Id), "未同时租用两台源表");
        }
        await Throws<ObjectDisposedException>(() => { disposed.GetSourceMeter("smu1"); return Task.CompletedTask; });
        await Throws<ArgumentException>(() => service.AcquireAsync(new object(), new Dictionary<string, HardwareDevice> { ["a"] = first, ["b"] = first }), "重复");
        await Throws<ArgumentException>(() => service.AcquireAsync(new object(), new Dictionary<string, HardwareDevice> { ["a"] = first, [" a "] = second }), "重复");
        await Throws<ArgumentException>(() => service.AcquireAsync(new object(), new Dictionary<string, HardwareDevice> { [" "] = first }), "Key");
        using (var held = await service.AcquireAsync(new object(), new Dictionary<string, HardwareDevice> { ["anotherStationKey"] = second }))
        {
            using var cts = new CancellationTokenSource();
            var pending = service.AcquireAsync(new object(), requests, cts.Token);
            Assert(service.IsInUse(first.Id) && !pending.IsCompleted, "同类型多设备未按物理 ID 排序加锁");
            cts.Cancel(); await Throws<OperationCanceledException>(() => pending);
            Assert(!service.IsInUse(first.Id) && service.IsInUse(second.Id), "取消未释放本次已取得的部分锁");
        }
        using var recovered = await service.AcquireAsync(new object(), requests);
        Assert(recovered.GetSourceMeter("smu2") is not null, "取消后不能重新租用");
    }
}
