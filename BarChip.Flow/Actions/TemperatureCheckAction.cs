using BarChip.Common.Models.Conditions;
using BarChip.Flow.Preflight;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction(Id, "温度检测", Scope = FlowActionScope.Preflight, IsCondition = true, SupportsScript = true,
    Display = "读取温控工位的实际温度，与该工位的目标温度和允许偏差比较。",
    IconGeometry = "M7,3 A2,2 0 0 1 11,3 V11 A4,4 0 1 1 7,11 Z M9,6 V14",
    ManualDebugBehavior = ManualDebugBehavior.AlwaysRun)]
public sealed class TemperatureCheckAction(IPreflightDevices devices) : BaseAction
{
    public const string Id = "preflight.temperature";
    public override string Name => "温度检测";

    public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        var data = context.GetData<ProductionPreflightData>();
        foreach (var station in data.Stations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var condition = station.TemperatureCondition ?? new TemperatureCondition();
            if (condition.Mode == TemperatureControlMode.Uncontrolled)
            {
                context.Log($"工位“{station.StationName}”配置为非温控，跳过温度检测。");
                continue;
            }

            var lower = condition.TargetTemperature + condition.LowerTolerance;
            var upper = condition.TargetTemperature + condition.UpperTolerance;
            if (!TemperatureCondition.IsFinite(lower) || !TemperatureCondition.IsFinite(upper) || lower > upper)
                throw new InvalidOperationException($"工位“{station.StationName}”的允许温度范围无效。");

            var actual = await devices.ReadTemperatureAsync(station.StationId, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (actual is null)
            {
                data.Reject(context, $"工位“{station.StationName}”没有已连接的温控器。");
                return;
            }
            if (!double.IsFinite(actual.Value))
                throw new InvalidOperationException($"工位“{station.StationName}”返回了无效温度读数。");

            var reading = $"工位“{station.StationName}”实测 {actual.Value:0.##} °C，允许 {lower:0.##} 至 {upper:0.##} °C";
            if (actual < lower || actual > upper)
            {
                data.Reject(context, reading + "，温度超限。");
                return;
            }
            context.Log(reading + "，温度通过。");
        }
    }
}
