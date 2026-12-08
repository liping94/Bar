namespace BarChip.Common.Models.Conditions;

/// <summary>
/// 测试条件校验错误的结构化描述；供配置保存（本地化提示）与运行准备（通用异常）共用。
/// </summary>
/// <param name="SectionKey">所属测试条件分组键（字面量或语言资源键）。</param>
/// <param name="MessageKey">错误消息对应的语言资源键；为空时回退到 <paramref name="FallbackMessage"/>。</param>
/// <param name="FallbackMessage">非本地化上下文使用的兜底说明文字。</param>
/// <param name="ConditionIndex">多组条件集合中的序号（从 1 开始）；单项条件为 null。</param>
/// <param name="Field">关联的字段名称。</param>
/// <param name="TargetName">关联的测点或规则名称。</param>
/// <param name="IsSectionKeyResource">指示 <paramref name="SectionKey"/> 是否为语言资源键。</param>
public sealed record ConditionValidationIssue(
    string SectionKey,
    string MessageKey,
    string FallbackMessage,
    int? ConditionIndex = null,
    string? Field = null,
    string? TargetName = null,
    bool IsSectionKeyResource = false);

/// <summary>
/// 统一测试条件校验契约；新增测试条件类实现此接口即可自动接入保存与运行校验管线。
/// </summary>
public interface IConditionValidatable
{
    /// <summary>
    /// 校验当前测试条件，返回发现的问题列表；无问题时返回空序列。
    /// </summary>
    /// <param name="index">当条件属于多组条件集合时传入 1 起算的序号。</param>
    IEnumerable<ConditionValidationIssue> ValidateCondition(int? index = null);
}
