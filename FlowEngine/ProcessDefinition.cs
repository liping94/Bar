namespace FlowEngine;

/// <summary>
/// 描述一个完整流程以及流程中的工位顺序。
/// </summary>
public sealed class ProcessDefinition
{
    private readonly List<StationDefinition> _stations;
    private object? _commonSettings;

    /// <summary>
    /// 初始化流程定义。
    /// </summary>
    /// <param name="name">流程显示名称。</param>
    /// <param name="stations">可选的初始工位集合。</param>
    public ProcessDefinition(
        string name,
        IEnumerable<StationDefinition>? stations = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("流程名称不能为空。", nameof(name));
        }

        Name = name.Trim();
        _stations = stations?.ToList() ?? [];
    }

    /// <summary>
    /// 获取流程显示名称。
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// 获取按照执行顺序排列的工位集合。
    /// </summary>
    public IReadOnlyList<StationDefinition> Stations => _stations;

    /// <summary>
    /// 设置所有工位通用的流程级配置，并返回当前流程对象以支持链式定义。
    /// </summary>
    /// <param name="settings">由业务项目自行定义的公共配置对象。</param>
    /// <returns>当前流程定义。</returns>
    /// <typeparam name="TSettings">流程级配置类型。</typeparam>
    public ProcessDefinition WithCommonSettings<TSettings>(
        TSettings settings)
        where TSettings : class
    {
        _commonSettings = settings ?? throw new ArgumentNullException(nameof(settings));
        return this;
    }

    /// <summary>
    /// 获取流程级公共配置的内部存储值。 该成员不属于业务层公共 API。
    /// </summary>
    internal object? CommonSettingsValue => _commonSettings;

    /// <summary>
    /// 添加一个工位，并返回当前流程对象以支持链式定义。
    /// </summary>
    /// <param name="station">要添加的工位。</param>
    /// <returns>当前流程定义。</returns>
    public ProcessDefinition Add(StationDefinition station)
    {
        if (station == null)
        {
            throw new ArgumentNullException(nameof(station));
        }

        _stations.Add(station);
        return this;
    }
}
