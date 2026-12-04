using BarChip.View.Store;

namespace BarChip.View.ViewModels.TestModels;

/// <summary>文件列表只携带名称；查看或复制时才补充当前条目的配置摘要。</summary>
public sealed class TestModelListItemViewModel(TestModelInfo info, bool isCurrent)
    : Share.Localization.LocalizedBindableBase
{
    public TestModelInfo Info { get; } = info;
    public Guid Id => Info.Id;
    public string Name => Info.Name;
    public string FileName => Info.FileName;
    public string Code => Info.Code;
    public bool IsCurrent => isCurrent;
    public bool IsLoaded { get; private set; }
    public int StationCount { get; private set; }
    public ModelCopyModule Available { get; private set; }
    public ModelCopyModule TemplateDependencies { get; private set; }
    internal ModelCopyModule LivRequiredBy { get; private set; }
    internal bool GradeNeedsFlow { get; private set; }
    internal bool QualificationNeedsFlow { get; private set; }
    public IReadOnlyList<string> StationNames { get; private set; } = Array.Empty<string>();
    public int ModuleCount => Enum.GetValues<ModelCopyModule>().Count(value => value != ModelCopyModule.None && Available.HasFlag(value));
    public bool HasNoStations => IsLoaded && StationCount == 0;

    /// <summary>只保存摘要，不把完整计划缓存在整个列表中。</summary>
    public void SetSavedDetails(TestModelPackage package, ModelCopyModule available)
    {
        Info.Code = package.Info.Code;
        Info.UpdatedAt = package.Info.UpdatedAt;
        var enabled = package.Condition.EnabledStations.ToArray();
        StationCount = enabled.Length;
        StationNames = enabled.Select((station, index) => station.Info?.Description
            ?? Language.LangService.Instance.Format("UiStation0", index + 1)).ToArray();
        Available = available;
        TemplateDependencies = package.TemplateDependencies;
        LivRequiredBy = package.LivRequiredBy;
        GradeNeedsFlow = package.GradeNeedsFlow;
        QualificationNeedsFlow = package.QualificationNeedsFlow;
        IsLoaded = true;
        foreach (var name in new[] { nameof(Code), nameof(StationCount), nameof(StationNames), nameof(Available),
            nameof(TemplateDependencies), nameof(ModuleCount), nameof(HasNoStations), nameof(IsLoaded) }) RaisePropertyChanged(name);
    }
}
