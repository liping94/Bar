using System.Collections.ObjectModel;
using Newtonsoft.Json;

namespace BarChip.Common.Models.Conditions;

public enum SpectralTestMode { Test, Skip }
public enum SpectralAnalysisMode { Dfb, Fp }
public enum SpectralTimingMode { Continuous, Pulse }

/// <summary>
/// 工位光谱仪工作参数、加电时序和测试点。
/// </summary>
public class SpectralCondition : ConditionItem, IConditionValidatable
{
   /// <summary>
   /// 初始化 SpectralCondition 实例。
   /// </summary>
   /// <param name="title">标题。</param>
   public SpectralCondition(string? title = null)
   {
      Title = title ?? "光谱测试";
      Type = DataType.Osa;
   }

   // 关闭可选参数时只修改启用状态，保留该参数的输入值。
   public SpectralTestMode TestMode { get; set => SetProperty(ref field, value); } = SpectralTestMode.Test;
   public SpectralAnalysisMode AnalysisMode { get; set => SetProperty(ref field, value); } = SpectralAnalysisMode.Dfb;
   public double CenterWavelength { get; set => SetProperty(ref field, value); } = 1301.5;
   public bool UseSpan { get; set => SetProperty(ref field, value); } = true;
   public double Span { get; set => SetProperty(ref field, value); } = 40;
   public bool UseSpectralWidthAttenuation { get; set => SetProperty(ref field, value); } = true;
   public double SpectralWidthAttenuation { get; set => SetProperty(ref field, value); } = 20;
   public bool UseMask { get; set => SetProperty(ref field, value); } = true;
   public double Mask { get; set => SetProperty(ref field, value); } = 0.4;

   // 加电和采样时序统一以微秒保存。
   public SpectralTimingMode TimingMode
   {
      get;
      set
      {
         if (!SetProperty(ref field, value)) return;
         RaisePropertyChanged(nameof(IsContinuous));
         RaisePropertyChanged(nameof(IsPulse));
      }
   }

   public double PulseWidth { get; set => SetProperty(ref field, value); } = 200;
   public double PulsePeriod { get; set => SetProperty(ref field, value); } = 1000;
   public double ContinuousPeriod { get; set => SetProperty(ref field, value); } = 1000;
   public double SamplingDelay { get; set => SetProperty(ref field, value); } = 1000;
   public double IntegrationTime { get; set => SetProperty(ref field, value); } = 60;

   [JsonIgnore] public bool IsContinuous => TimingMode == SpectralTimingMode.Continuous;
   [JsonIgnore] public bool IsPulse => TimingMode == SpectralTimingMode.Pulse;

   /// <summary>按配置顺序保存的波长差规则。</summary>
   [JsonProperty(Required = Required.DisallowNull, ObjectCreationHandling = ObjectCreationHandling.Replace)]
   public ObservableCollection<WavelengthDifferenceRule> WavelengthDifferenceRules
   {
      get;
      set => SetProperty(ref field, value);
   } = [];

   public IEnumerable<WavelengthDifferenceRuleError> GetWavelengthDifferenceRuleErrors(WavelengthDifferenceRule rule)
   {
      var name = rule.Name?.Trim();
      if (string.IsNullOrEmpty(name))
         yield return WavelengthDifferenceRuleError.NameRequired;
      else if (WavelengthDifferenceRules.Any(other => !ReferenceEquals(other, rule)
         && string.Equals(other?.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase)))
         yield return WavelengthDifferenceRuleError.DuplicateName;
      if (!rule.IsEnabled)
         yield break;

      // 删除的点位保留原身份，禁止同名新点接替旧引用。
      var hasMinuend = rule.MinuendPointId is { } minuend && ConditionItems.Any(point => point.PointId == minuend);
      var hasSubtrahend = rule.SubtrahendPointId is { } subtrahend && ConditionItems.Any(point => point.PointId == subtrahend);
      if (!hasMinuend)
         yield return WavelengthDifferenceRuleError.MinuendRequired;
      if (!hasSubtrahend)
         yield return WavelengthDifferenceRuleError.SubtrahendRequired;
      if (hasMinuend && hasSubtrahend && rule.MinuendPointId == rule.SubtrahendPointId)
         yield return WavelengthDifferenceRuleError.SamePoint;
   }

   /// <inheritdoc />
   public IEnumerable<ConditionValidationIssue> ValidateCondition(int? index = null)
   {
      if (Type != DataType.Osa)
         yield return new("Spectral", "", "光谱配置的类别与来源不一致。");
      foreach (var issue in ValidateRuleIssues())
         yield return issue;
   }

   private IEnumerable<ConditionValidationIssue> ValidateRuleIssues()
   {
      foreach (var rule in WavelengthDifferenceRules)
      {
         if (rule is null)
         {
            yield return new("Spectral", "", "波长差规则集合包含空项。");
            continue;
         }
         foreach (var error in GetWavelengthDifferenceRuleErrors(rule))
         {
            var (messageKey, message) = error switch
            {
               WavelengthDifferenceRuleError.NameRequired => ("UiWavelengthRuleNameRequired", "请输入规则名称。"),
               WavelengthDifferenceRuleError.DuplicateName => ("UiWavelengthRuleDuplicateName", "规则名称已存在。"),
               WavelengthDifferenceRuleError.MinuendRequired => ("UiWavelengthRuleMinuendRequired", "请选择有效的被减点。"),
               WavelengthDifferenceRuleError.SubtrahendRequired => ("UiWavelengthRuleSubtrahendRequired", "请选择有效的减数点。"),
               WavelengthDifferenceRuleError.SamePoint => ("UiWavelengthRuleSamePoint", "请选择两个不同的测试点。"),
               _ => throw new ArgumentOutOfRangeException(nameof(error))
            };
            yield return new("Spectral", messageKey, $"波长差规则“{rule.Name}”：{message}", TargetName: rule.Name);
         }
      }
   }

   public void ValidateWavelengthDifferenceRules()
   {
      if (ValidateRuleIssues().FirstOrDefault() is { } issue)
         throw new InvalidOperationException(issue.FallbackMessage);
   }
}
