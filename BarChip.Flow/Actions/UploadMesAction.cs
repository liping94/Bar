using BarChip.Common.Models;
using BarChip.Flow.Extensions;
using BarChip.Flow.Operation;
using FlowEngine;

namespace BarChip.Flow.Actions;

/// <summary>
/// 上传mes系统示例：读取生产身份、判定结果、实测指标以及机台条码规则，组装 MES 上报载荷。
/// </summary>
[FlowAction(ActionId, "上传Mes", Display = "数据上传Mes系统", SupportsScript = true, Icon = "Mes", Availability = FlowActionAvailability.Demonstration, ManualDebugBehavior = ManualDebugBehavior.Skip)]
public class UploadMesAction : BaseAction
{
   public const string ActionId = "builtin.upload.mes";

   public override string Name => "Mes上传";

   /// <summary>
   /// 读取当前 Chip 的测试结果、物料信息与机台条码设置，并示范组装 MES 上传报文。
   /// </summary>
   public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      await context.WaitIfPausedAsync(cancellationToken);
      cancellationToken.ThrowIfCancellationRequested();
      if (!Enable) return;

      var data = context.GetData<OperationRunData>();
      var plan = context.TryGetCommonSettings<ITestPlanSettings>();
      var machine = context.TryGetCommonSettings<IMachineTestConfiguration>()?.MachineTestSettings;

      var payload = BuildMesPayloadExample(data, plan, machine);
      context.Log(
          $"MES 上传示例：Bar={payload.BarNo}, ChipNo={payload.ChipNo ?? "-"}, 工位={payload.StationName}, "
          + $"产品={payload.ProductNo ?? "-"}, 批次={payload.LotNo ?? "-"}, 操作员={payload.Operator ?? "-"}, "
          + $"判定={(payload.Passed?.ToString() ?? "未判定")}, 分档={payload.Rank ?? "-"}, NG={payload.NgCode ?? "-"}, "
          + $"条码规则={machine?.RecognitionMode}(Bar长={machine?.BarIdentifierLength ?? 2}/Chip长={machine?.ChipIdentifierLength ?? 2})。");

      // 接入真实 MES 时：在构造函数注入自定义的 IMesClient 服务并在 BarChip.App / Prism 容器注册实现，
      // 然后在此处调用：await mesClient.UploadChipAsync(payload, cancellationToken);
   }

   private static MesChipPayloadExample BuildMesPayloadExample(
       OperationRunData data,
       ITestPlanSettings? plan,
       MachineTestSettings? machine) => new(
           TestRunId: data.TestRunId,
           StationId: data.StationId,
           StationName: data.StationName,
           BarNo: data.BarName,
           ChipNumber: data.ChipNumber,
           ChipId: data.Result.ChipId ?? $"{data.BarName}/{data.ChipNumber}",
           ChipNo: data.Result.ChipNo,
           ProductNo: data.Product,
           LotNo: data.LotNoFallback(data.Batch),
           WaferNo: data.Wafer,
           Operator: data.Operator,
           Passed: data.Result.Passed,
           Rank: data.Result.Rank,
           NgCode: data.Result.NgCode,
           ChipsPerBar: plan?.ChipsPerBar ?? data.ChipCount,
           RecognitionMode: machine?.RecognitionMode ?? IdentifierRecognitionMode.ManualWithRules,
           IthMa: data.Result.LivResults.LastOrDefault()?.Ith,
           CenterWavelengthNm: data.Result.OsaPoints.LastOrDefault()?.CenterWavelength);

   private sealed record MesChipPayloadExample(
       Guid TestRunId,
       Guid StationId,
       string StationName,
       string BarNo,
       int ChipNumber,
       string ChipId,
       string? ChipNo,
       string? ProductNo,
       string? LotNo,
       string? WaferNo,
       string? Operator,
       bool? Passed,
       string? Rank,
       string? NgCode,
       int ChipsPerBar,
       IdentifierRecognitionMode RecognitionMode,
       double? IthMa,
       double? CenterWavelengthNm);
}

file static class UploadMesActionExtensions
{
   public static string? LotNoFallback(this OperationRunData data, string? batch)
       => string.IsNullOrWhiteSpace(data.Result.LotNo) ? batch : data.Result.LotNo;
}
