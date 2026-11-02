using BarChip.View.Store;

namespace BarChip.View.ViewModels.TestModels;

/// <summary>
/// 初始化 TestModelListItemViewModel 实例。
/// </summary>
/// <param name="info">描述信息。</param>
/// <param name="stationCount">工位数量。</param>
/// <param name="available">来源型号已保存且可以复制的配置模块。</param>
/// <param name="isCurrent">是否为当前激活的测试型号。</param>
/// <param name="templateDependencies">参与型号复制的配置模块。</param>
public sealed class TestModelListItemViewModel(TestModelInfo info, int stationCount, ModelCopyModule available, bool isCurrent, ModelCopyModule templateDependencies = ModelCopyModule.None, IReadOnlyList<string>? stationNames = null)
    : Share.Localization.LocalizedBindableBase
{
    /// <summary>只读工位摘要，不在型号管理中编辑实际测试参数。</summary>
    public IReadOnlyList<string> StationNames { get; } = stationNames ?? Array.Empty<string>();
    public int ModuleCount => Enum.GetValues<ModelCopyModule>().Count(value => value != ModelCopyModule.None && available.HasFlag(value));
    public bool HasNoStations => StationCount == 0;
    [Language.LocalizedProperty] public string ConfigurationSummary => Language.LangService.Instance.Format("Ui01Settings", (HasNoStations ? Language.LangService.Instance.GetValue("UiNoStationsConfigured") : Language.LangService.Instance.Format("Ui0Stations", StationCount)), ModuleCount);
    /// <summary>
    /// 复制模板所需的配置模块。
    /// </summary>
    public ModelCopyModule TemplateDependencies { get; } = templateDependencies;
    /// <summary>
    /// 描述信息。
    /// </summary>
    public TestModelInfo Info { get; } = info;
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public Guid Id => Info.Id;
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name => Info.Name;
    /// <summary>
    /// 测试型号编码。
    /// </summary>
    public string Code => Info.Code;
    /// <summary>
    /// 工位数量。
    /// </summary>
    public int StationCount => stationCount;
    /// <summary>
    /// 来源型号已保存且可以复制的配置模块。
    /// </summary>
    public ModelCopyModule Available => available;
    /// <summary>
    /// 是否当前实例。
    /// </summary>
    public bool IsCurrent => isCurrent;
    /// <summary>
    /// 副标题。
    /// </summary>
    [Language.LocalizedProperty] public string Subtitle => Language.LangService.Instance.Format("Ui01Stations", Code, StationCount);
    /// <summary>
    /// 当前显示标签。
    /// </summary>
    [Language.LocalizedProperty] public string CurrentLabel => IsCurrent ? Language.LangService.Instance.GetValue("UiInUse") : "";
}
