namespace FlowEngine;

/// <summary>
/// 描述一个工位以及工位中的 Action 顺序。
/// </summary>
public sealed class StationDefinition
{
    private readonly List<IFlowAction> _actions;
    private object? _settings;

    /// <summary>
    /// 初始化工位定义。
    /// </summary>
    /// <param name="name">工位显示名称。</param>
    /// <param name="actions">可选的初始 Action 集合。</param>
    public StationDefinition(
        string name,
        IEnumerable<IFlowAction>? actions = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("工位名称不能为空。", nameof(name));
        }

        Name = name.Trim();
        _actions = actions?.ToList() ?? [];
    }

    /// <summary>
    /// 获取工位显示名称。
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// 获取按照执行顺序排列的 Action 集合。
    /// </summary>
    public IReadOnlyList<IFlowAction> Actions => _actions;

    /// <summary>正常完成或主动提前结束时执行一次；取消和失败时不执行。</summary>
    public IFlowAction? CompletionAction { get; private set; }

    /// <summary>单独登记结束处理，避免提前退出普通步骤时把收尾一起跳过。</summary>
    public StationDefinition WithCompletion(IFlowAction action)
    {
        CompletionAction = action ?? throw new ArgumentNullException(nameof(action));
        return this;
    }

    /// <summary>
    /// 设置当前工位专用的配置，并返回当前工位对象以支持链式定义。
    /// </summary>
    /// <param name="settings">由业务项目自行定义的工位配置对象。</param>
    /// <returns>当前工位定义。</returns>
    /// <typeparam name="TSettings">工位配置类型。</typeparam>
    public StationDefinition WithSettings<TSettings>(
        TSettings settings)
        where TSettings : class
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        return this;
    }

    /// <summary>
    /// 获取工位配置的内部存储值。 该成员不属于业务层公共 API。
    /// </summary>
    internal object? SettingsValue => _settings;

    /// <summary>
    /// 添加一个具体 Action，并返回当前工位对象以支持链式定义。
    /// </summary>
    /// <param name="action">要添加的 Action 实例。</param>
    /// <returns>当前工位定义。</returns>
    public StationDefinition Add(IFlowAction action)
    {
        if (action == null)
        {
            throw new ArgumentNullException(nameof(action));
        }

        _actions.Add(action);
        return this;
    }

    /// <summary>
    /// 添加多个 Action，并返回当前工位对象。
    /// </summary>
    /// <param name="actions">要添加的 Action 集合。</param>
    /// <returns>当前工位定义。</returns>
    public StationDefinition AddRange(IEnumerable<IFlowAction> actions)
    {
        if (actions == null)
        {
            throw new ArgumentNullException(nameof(actions));
        }

        foreach (var action in actions)
        {
            Add(action);
        }

        return this;
    }

}
