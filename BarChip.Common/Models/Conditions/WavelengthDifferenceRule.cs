namespace BarChip.Common.Models.Conditions;

/// <summary>工位内的一条波长差规则，两端引用同工位的光谱测试点。</summary>
public sealed class WavelengthDifferenceRule : PointConditionBase
{
   public const string SourceId = "osa-wavelength-difference";

   public bool IsEnabled { get; set => Set(ref field, value); } = true;
   public Guid? MinuendPointId { get; set => Set(ref field, value); }
   public Guid? SubtrahendPointId { get; set => Set(ref field, value); }

   /// <summary>选点和删除确认共用相同的引用判定。</summary>
   public bool References(Guid pointId) => MinuendPointId == pointId || SubtrahendPointId == pointId;
}

public enum WavelengthDifferenceRuleError
{
   NameRequired,
   DuplicateName,
   MinuendRequired,
   SubtrahendRequired,
   SamePoint
}
