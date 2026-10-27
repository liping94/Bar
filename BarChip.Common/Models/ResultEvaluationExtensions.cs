namespace BarChip.Common.Models;

/// <summary>
/// 定义工位配置创建合格性判定计划和参数分档计划的接口，供 Action 使用。
/// </summary>
public interface IResultEvaluationSettings
{
    /// <summary>
    /// 验证当前合格条件，并创建包含启用规则的合格性判定计划。
    /// </summary>
    /// <returns>使用闭区间 [Min, Max] 的判定计划；没有启用规则时返回空计划。</returns>
    QualificationEvaluationPlan CreateQualificationPlan();

    /// <summary>
    /// 验证当前参数分档配置，并创建包含启用规则的分档计划。
    /// </summary>
    /// <returns>使用左闭右开区间 [Min, Max) 的分档计划；没有启用规则时返回空计划。</returns>
    GradeEvaluationPlan CreateGradePlan();
}

/// <summary>
/// 提供针对 <see cref="ResultItem" /> 测试结果的合格性判定和参数分档扩展方法。
/// </summary>
public static class ResultEvaluationExtensions
{
    /// <summary>
    /// 使用指定计划判断测试结果是否满足全部合格条件。
    /// </summary>
    /// <param name="result">待判定的测试结果，应已写入本次测试所需的属性值。</param>
    /// <param name="plan">已验证并冻结规则的合格性判定计划，可用于多份测试结果。</param>
    /// <returns>包含总体状态和逐条规则明细的判定结果；空计划的状态为 <see cref="QualificationStatus.NotConfigured" />。</returns>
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
    public static IReadOnlyList<GradeMatchResult> EvaluateGrades(this ResultItem result, IResultEvaluationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return result.EvaluateGrades(settings.CreateGradePlan());
    }
}
