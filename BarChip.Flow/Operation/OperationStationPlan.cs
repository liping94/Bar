using BarChip.Common.Models;
using BarChip.Flow.Configuration;

namespace BarChip.Flow.Operation;

/// <summary>由一次脱离编辑界面的工位快照准备，可在同一生产任务的多根 Bar 间复用。</summary>
public sealed class OperationStationPlan
{
    internal IOperationStationSettings Station { get; }
    internal FlowConfiguration Flow { get; }
    public PointPlan Points { get; }
    private readonly Lazy<(QualificationEvaluationPlan Qualification, GradeEvaluationPlan Grading)> _evaluation;

    internal OperationStationPlan(IOperationStationSettings station, FlowConfiguration flow, PointPlan points)
    {
        Station = station;
        Flow = flow;
        Points = points;
        _evaluation = new(CreateEvaluationPlans);
    }

    internal (QualificationEvaluationPlan Qualification, GradeEvaluationPlan Grading) Evaluation => _evaluation.Value;

    private (QualificationEvaluationPlan Qualification, GradeEvaluationPlan Grading) CreateEvaluationPlans()
    {
        GradeEvaluationPlan grading;
        QualificationEvaluationPlan qualification;
        try { grading = Station.CreateGradePlan(); }
        catch (InvalidOperationException ex) { throw new InvalidOperationException($"分档配置无效：{ex.Message}", ex); }
        try { qualification = Station.CreateQualificationPlan(); }
        catch (InvalidOperationException ex) { throw new InvalidOperationException($"合格条件无效：{ex.Message}", ex); }
        return (qualification, grading);
    }
}
