using BarChip.Flow.Configuration;
using Microsoft.CodeAnalysis;
using BarChip.Hardware.Abstractions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BarChip.Flow.Scripting;

/// <summary>
/// 自动识别脚本文本中的字面量 Key；Action 不需声明设备，运行时按 Key 校验并取得实例。
/// </summary>
public static class StationDeviceUsage
{
    /// <summary>
    /// 按稳定标识查找匹配的条目。
    /// </summary>
    /// <param name="node">流程节点。</param>
    /// <returns>需要申请的设备类型及绑定键集合。</returns>
    public static IReadOnlyList<StationDeviceRequest> Find(FlowNode node)
    {
        if (node.Mode != FlowExecutionMode.Script)
            return [];
        var requests = new List<StationDeviceRequest>();
        var root = CSharpSyntaxTree.ParseText(node.Script ?? "", new CSharpParseOptions(kind: SourceCodeKind.Script)).GetRoot();
        foreach (var creation in root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
        {
            if (creation.Type.ToString().Split('.').Last() != nameof(StationDeviceRequest)
                || creation.ArgumentList?.Arguments is not { Count: 2 } args
                || args[0].Expression is not MemberAccessExpressionSyntax member
                || !Enum.TryParse<StationDeviceKinds>(member.Name.Identifier.ValueText, out var kind)
                || args[1].Expression is not LiteralExpressionSyntax literal || !literal.IsKind(SyntaxKind.StringLiteralExpression)) continue;
            requests.Add(new(kind, literal.Token.ValueText.Trim()));
        }
        foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (call.Expression is not MemberAccessExpressionSyntax method || call.ArgumentList.Arguments.Count != 1
                || call.ArgumentList.Arguments[0].Expression is not LiteralExpressionSyntax literal
                || !literal.IsKind(SyntaxKind.StringLiteralExpression)) continue;
            var kind = method.Name.Identifier.ValueText switch
            {
                "GetSourceMeter" => StationDeviceKinds.SourceMeter,
                "GetSpectrometer" => StationDeviceKinds.Spectrometer,
                "GetMotionController" => StationDeviceKinds.MotionController,
                "GetOpticalSwitch" => StationDeviceKinds.OpticalSwitch,
                "GetElectricalSwitch" => StationDeviceKinds.ElectricalSwitch,
                "GetDigitalMultimeter" => StationDeviceKinds.DigitalMultimeter,
                _ => (StationDeviceKinds)0
            };
            if (kind != 0) requests.Add(new(kind, literal.Token.ValueText.Trim()));
        }
        return [.. requests.Distinct()];
    }
}
