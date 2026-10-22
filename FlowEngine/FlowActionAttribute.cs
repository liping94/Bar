namespace FlowEngine;

/// <summary>将具体 Action 暴露给流程编辑器。Id 发布后应保持稳定。</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class FlowActionAttribute(string id, string name) : Attribute
{
    public string Id { get; } = id;
    public string Name { get; } = name;
    public string Display { get; set; } = "";
    public string Icon { get; set; } = "Action";
    /// <summary>可选矢量路径数据，由界面解析；优先于图片和内置图标。</summary>
    public string? IconGeometry { get; set; }
    /// <summary>Action 所在程序集中的 EmbeddedResource PNG 名称。</summary>
    public string? IconResource { get; set; }
    public bool SupportsScript { get; set; }
}

/// <summary>声明可以编辑和保存的 Action 参数，不暴露设备服务等运行时成员。</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class FlowParameterAttribute(string title) : Attribute
{
    public string Title { get; } = title;
    public string Description { get; set; } = "";
    public int Order { get; set; }
    public object? DefaultValue { get; set; }
    public bool Required { get; set; }
    public double Minimum { get; set; } = double.NegativeInfinity;
    public double Maximum { get; set; } = double.PositiveInfinity;
}
