namespace BarChip.Common.Models;

/// <summary>
/// 定义工位配置创建合格性判定计划和参数分档计划的接口，供 Action 使用。
/// </summary>
/// <remarks>
/// 实现方负责验证配置，并将启用规则转换为独立的配置快照，使调用方无需依赖界面层配置类型。
/// 创建计划可能包含配置规范化操作；具体副作用及异常由实现方说明。
/// </remarks>
public interface IResultEvaluationSettings
{
    /// <summary>
    /// 验证当前合格条件，并创建包含启用规则的合格性判定计划。
    /// </summary>
    /// <returns>使用闭区间 [Min, Max] 的判定计划；没有启用规则时返回空计划。</returns>
    /// <remarks>无效配置应通过异常报告，不应替换为空计划或默认合格结果。</remarks>
    QualificationEvaluationPlan CreateQualificationPlan();

    /// <summary>
    /// 验证当前参数分档配置，并创建包含启用规则的分档计划。
    /// </summary>
    /// <returns>使用左闭右开区间 [Min, Max) 的分档计划；没有启用规则时返回空计划。</returns>
    /// <remarks>各属性独立分档，分档计划不负责确定整颗 Chip 的合格结论。</remarks>
    GradeEvaluationPlan CreateGradePlan();
}

/// <summary>
/// 提供针对 <see cref="ResultItem"/> 测试结果的合格性判定和参数分档扩展方法。
/// </summary>
/// <remarks>
/// 这些方法读取测试结果并返回判定明细，不修改测试结果、不写入整颗 Chip 的结论，也不执行持久化。
/// LIV 读取外部数值属性；OSA 通过稳定的点位标识读取对应 OsaPoint 的内部属性，不使用集合下标匹配点位。
/// </remarks>
public static class ResultEvaluationExtensions
{
    /// <summary>
    /// 使用指定计划判断测试结果是否满足全部合格条件。
    /// </summary>
    /// <param name="result">待判定的测试结果，应已写入本次测试所需的属性值。</param>
    /// <param name="plan">已验证并冻结规则的合格性判定计划，可用于多份测试结果。</param>
    /// <returns>
    /// 包含总体状态和逐条规则明细的判定结果；空计划的状态为
    /// <see cref="QualificationStatus.NotConfigured"/>。
    /// </returns>
    /// <remarks>
    /// 每条规则使用闭区间 [Min, Max]。属性缺失、点位缺失或重复、空值及非有限数值按
    /// <see cref="QualificationStatus.InvalidResult"/> 处理，不以零值替代。
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result"/> 或 <paramref name="plan"/> 为 <see langword="null"/>。
    /// </exception>
    public static QualificationEvaluationResult EvaluateQualification(this ResultItem result, QualificationEvaluationPlan plan)
    {
        ArgumentNullException.ThrowIfNull(result); ArgumentNullException.ThrowIfNull(plan);
        return plan.Evaluate(result);
    }
    /// <summary>
    /// 使用指定计划对测试结果中的各个属性独立执行参数分档。
    /// </summary>
    /// <param name="result">待分档的测试结果，应已写入本次测试所需的属性值。</param>
    /// <param name="plan">已验证并冻结规则的分档计划，可用于多份测试结果。</param>
    /// <returns>按计划规则顺序排列的只读分档结果集合；空计划返回空集合。</returns>
    /// <remarks>
    /// 每个档位使用左闭右开区间 [Min, Max)。单一匹配、无匹配、多重匹配及无效测量值分别对应
    /// <see cref="GradeMatchStatus.Matched"/>、<see cref="GradeMatchStatus.NG"/>、
    /// <see cref="GradeMatchStatus.Conflict"/> 和 <see cref="GradeMatchStatus.InvalidResult"/>。
    /// 分档状态不自动转换为整颗 Chip 的合格结论。
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result"/> 或 <paramref name="plan"/> 为 <see langword="null"/>。
    /// </exception>
    public static IReadOnlyList<GradeMatchResult> EvaluateGrades(this ResultItem result, GradeEvaluationPlan plan)
    {
        ArgumentNullException.ThrowIfNull(result); ArgumentNullException.ThrowIfNull(plan);
        return plan.Evaluate(result);
    }
    /// <summary>
    /// 根据当前工位配置创建合格性判定计划，并判定指定测试结果。
    /// </summary>
    /// <param name="result">待判定的测试结果。</param>
    /// <param name="settings">提供合格性判定计划的工位配置。</param>
    /// <returns>包含总体状态、属性值、合格范围及失败原因的判定结果。</returns>
    /// <remarks>
    /// 每次调用均通过 <see cref="IResultEvaluationSettings.CreateQualificationPlan"/> 创建新计划，
    /// 配置验证异常直接向调用方传播。批量判定且要求规则保持一致时，应预先创建计划并使用接收计划的重载。
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result"/>、<paramref name="settings"/> 或配置返回的计划为 <see langword="null"/>。
    /// </exception>
    public static QualificationEvaluationResult EvaluateQualification(this ResultItem result, IResultEvaluationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return result.EvaluateQualification(settings.CreateQualificationPlan());
    }
    /// <summary>
    /// 根据当前工位配置创建分档计划，并对指定测试结果执行参数分档。
    /// </summary>
    /// <param name="result">待分档的测试结果。</param>
    /// <param name="settings">提供分档计划的工位配置。</param>
    /// <returns>按计划规则顺序排列的只读分档结果集合；没有启用规则时返回空集合。</returns>
    /// <remarks>
    /// 每次调用均通过 <see cref="IResultEvaluationSettings.CreateGradePlan"/> 创建新计划，
    /// 配置验证异常直接向调用方传播。批量分档且要求规则保持一致时，应预先创建计划并使用接收计划的重载。
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result"/>、<paramref name="settings"/> 或配置返回的计划为 <see langword="null"/>。
    /// </exception>
    public static IReadOnlyList<GradeMatchResult> EvaluateGrades(this ResultItem result, IResultEvaluationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return result.EvaluateGrades(settings.CreateGradePlan());
    }
}
