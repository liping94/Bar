// 文档配套参考代码，当前不参与产品编译，也没有注册模拟设备。
// 采用前先按《曲线图表接入与数据流开发指南》给 OperationRunData 增加 RecordCurves。
// 随后可将本文件复制到 BarChip.Flow/Operation/IrvrChartIntegration.cs。
using FlowEngine;

namespace BarChip.Flow.Operation;

public static class IrvrChartContract
{
    public const string ActionId = "builtin.irvr";
    public const string ChartKey = "irvr";
    public const string UsageKey = "IRVR";
    public const string CurrentSource = "reverseCurrent";
}

// 本示例约定：反向电压幅值 V、反向电流幅值 μA。
// 单位及符号处理由采集实现完成，图表配置不会转换数据。
public sealed record IrvrScanResult(double[] VoltageVolts, double[] CurrentMicroamps);

public interface IIrvrScanner
{
    // 实现者负责实际扫描、设备租用/释放、暂停/取消，以及返回统一单位的数据。
    Task<IrvrScanResult> ScanAsync(IProcessContext context, CancellationToken cancellationToken);
}

[FlowAction(IrvrChartContract.ActionId, "IRVR 扫描",
    Display = "反向电压与反向电流曲线", Icon = "Action")]
public sealed class IrvrScanAction(IIrvrScanner scanner) : IFlowAction
{
    public string Name => "IRVR 扫描";

    public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        await context.WaitIfPausedAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var data = context.GetData<OperationRunData>();
        var result = await scanner.ScanAsync(context, cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();
        data.RecordIrvr(result.VoltageVolts, result.CurrentMicroamps);
        context.Log($"IRVR 已提交 {result.VoltageVolts.Length} 个采样点。");
        // 曲线提交不代表测试合格；判定应由实际算法另行上报。
    }
}

public static class IrvrRunDataExtensions
{
    public static void RecordIrvr(this OperationRunData data,
        double[] voltageVolts, double[] currentMicroamps)
    {
        ArgumentNullException.ThrowIfNull(data);
        data.RecordCurves(IrvrChartContract.ChartKey, new[]
        {
            new OperationCurveSeries("反向电流 (μA)", voltageVolts, currentMicroamps)
            {
                SourceKey = IrvrChartContract.CurrentSource
            }
        });
    }
}
