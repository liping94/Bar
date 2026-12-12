namespace FlowEngine;

/// <summary>
/// 将具体 Action 暴露给流程编辑器。Id 发布后应保持稳定。
/// </summary>
/// <param name="id">稳定标识。</param>
/// <param name="name">名称。</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class FlowActionAttribute(string id, string name) : Attribute
{
    /// <summary>可编排的流程范围，现有工位 Action 默认属于工位流程。</summary>
    public FlowActionScope Scope { get; set; } = FlowActionScope.Station;
    /// <summary>动作接入状态，生产运行只接受 Production。</summary>
    public FlowActionAvailability Availability { get; set; } = FlowActionAvailability.Production;
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public string Id { get; } = id;
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name { get; } = name;
    /// <summary>
    /// 界面说明文字。
    /// </summary>
    public string Display { get; set; } = "";
    /// <summary>
    /// 图标资源。
    /// </summary>
    public string Icon { get; set; } = "Action";
    /// <summary>
    /// 可选矢量路径数据，由界面解析；优先于图片和内置图标。
    /// </summary>
    public string? IconGeometry { get; set; }
    /// <summary>
    /// Action 所在程序集中的 EmbeddedResource PNG 名称。
    /// </summary>
    public string? IconResource { get; set; }
    /// <summary>
    /// 是否支持脚本执行。
    /// </summary>
    public bool SupportsScript { get; set; }
    /// <summary>逐点执行的条件来源标识；未指定时每次扫描执行一次。</summary>
    public string? PointSource { get; set; }
    /// <summary>动作结束时是否必须已上报当前图表的曲线。</summary>
    public bool RequiresCurve { get; set; }

    /// <summary>条件节点额外提供“不满足”出口。</summary>
    public bool IsCondition { get; set; }

    /// <summary>节点只提供右侧成功出口，不提供异常或条件分支。</summary>
    public bool SingleSuccessOutput { get; set; }

    /// <summary>整根 Bar 成功完成后统一执行，不参与逐颗 Chip 循环。</summary>
    public bool DeferredAfterBar { get; set; }

    /// <summary>声明该动作在首页手动调试中的默认执行策略。</summary>
    public ManualDebugBehavior ManualDebugBehavior { get; set; } = ManualDebugBehavior.Selectable;
}

/// <summary>首页手动调试对流程动作的默认处理策略。</summary>
public enum ManualDebugBehavior
{
    /// <summary>允许在首页按本次调试需要选择是否执行。</summary>
    Selectable,
    /// <summary>手动调试时始终执行，不显示为可选测项。</summary>
    AlwaysRun,
    /// <summary>手动调试时自动跳过。</summary>
    Skip
}

/// <summary>
/// 声明可以编辑和保存的 Action 参数，不暴露设备服务等运行时成员。
/// </summary>
/// <param name="title">标题。</param>
[AttributeUsage(AttributeTargets.Property)]
public sealed class FlowParameterAttribute(string title) : Attribute
{
    /// <summary>
    /// 标题。
    /// </summary>
    public string Title { get; } = title;
    /// <summary>
    /// 描述信息。
    /// </summary>
    public string Description { get; set; } = "";

    /// <summary>由宿主提供的动态选项来源；值仍按声明的参数类型保存。</summary>
    public string? OptionsSource { get; set; }
    /// <summary>指定依赖参数；依赖值不匹配时在流程属性面板中隐藏此参数。</summary>
    public string? VisibleWhen { get; set; }
    /// <summary>依赖参数需要匹配的文本值。</summary>
    public string? VisibleWhenValue { get; set; }
    /// <summary>枚举参数在属性面板中以单选项呈现。</summary>
    public bool RadioButtons { get; set; }
    /// <summary>
    /// 排列顺序。
    /// </summary>
    public int Order { get; set; }
    /// <summary>
    /// 缺省值。
    /// </summary>
    public object? DefaultValue { get; set; }
    /// <summary>
    /// 是否必填。
    /// </summary>
    public bool Required { get; set; }
    /// <summary>
    /// 范围下限。
    /// </summary>
    public double Minimum { get; set; } = double.NegativeInfinity;
    /// <summary>
    /// 范围上限。
    /// </summary>
    public double Maximum { get; set; } = double.PositiveInfinity;
}

/// <summary>动作的生产可用状态。</summary>
public enum FlowActionAvailability { Production, Demonstration, Unimplemented }

/// <summary>声明 Action 支持的运行上下文和动作库。</summary>
[Flags]
public enum FlowActionScope { Station = 1, Preflight = 2, Shared = Station | Preflight }
