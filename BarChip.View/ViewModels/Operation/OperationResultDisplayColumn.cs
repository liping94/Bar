using BarChip.Common.Models;
using BarChip.Language;
using BarChip.View.Models.Operation;

namespace BarChip.View.ViewModels.Operation;

public enum OperationResultCellStatus { Default, Pass, Fail, Invalid, Unjudged }

/// <summary>将一个已配置的字段和它的显示规则投影为表格列。</summary>
public sealed record OperationResultDisplayColumn(OperationResultColumn Field, OperationResultColumnSetting Setting,
   OperationResultPalette Palette, Guid? StationId = null)
{
   public string Header => string.IsNullOrWhiteSpace(Setting.Alias) ? Field.Header : Setting.Alias;
   internal bool AppliesTo(OperationResultRowViewModel row) => StationId is null || row.StationId == StationId;

   internal OperationResultCellStatus GetStatus(OperationResultRowViewModel row) =>
      AppliesTo(row) && Field.GradeTarget is { } target
         ? GetStatus(row.QualificationItems(target)) : OperationResultCellStatus.Default;

   private OperationResultCellStatus GetStatus(IEnumerable<QualificationMatchResult> matches) =>
      Setting.UseQualification && Field.GradeTarget is not null
         ? SummarizeQualification(matches) : OperationResultCellStatus.Default;

   internal static OperationResultCellStatus SummarizeQualification(IEnumerable<QualificationMatchResult> matches)
   {
      // 同一指标可能有多条规则。仅汇总该指标本次已保存的明细。
      var status = OperationResultCellStatus.Unjudged;
      foreach (var match in matches)
      {
         if (match.Status == QualificationStatus.InvalidResult) return OperationResultCellStatus.Invalid;
         if (match.Status == QualificationStatus.Failed) status = OperationResultCellStatus.Fail;
         else if (match.Status == QualificationStatus.Passed && status == OperationResultCellStatus.Unjudged)
            status = OperationResultCellStatus.Pass;
      }
      return status;
   }

   internal string? Describe(OperationResultRowViewModel row) =>
      AppliesTo(row) && Field.GradeTarget is { } target ? Describe(row.QualificationItems(target)) : null;

   internal string? Describe(IEnumerable<QualificationMatchResult> matches)
   {
      var language = LangService.Instance;
      var status = GetStatus(matches);
      if (status == OperationResultCellStatus.Default) return null;
      if (status == OperationResultCellStatus.Unjudged) return language.GetValue("UiOperationResultNoQualification");
      return string.Join(Environment.NewLine, matches.Select(match =>
         language.Format("UiOperationResultQualificationTooltip", match.RuleNumber, match.Min, match.Max, Field.Unit,
            language.GetValue(match.Status switch
            {
               QualificationStatus.Passed => "UiOperationResultPass",
               QualificationStatus.Failed => "UiOperationResultFail",
               _ => "UiInvalidData"
            })) + (string.IsNullOrWhiteSpace(match.Message) ? "" : $" · {language.TranslateMessage(match.Message)}")));
   }
}
