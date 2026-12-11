using BarChip.View.Services.Evaluation;
using System.Collections.ObjectModel;
using System.Windows;

namespace BarChip.View.ViewModels.Evaluation;

public sealed class GradeNodeViewModel : BarChip.Share.Localization.LocalizedBindableBase
{
    private readonly Action<GradeNodeViewModel>? _toggleEnabled;
    /// <summary>
    /// 初始化 GradeNodeViewModel 实例。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="depth">层级深度。</param>
    /// <param name="toggleEnabled">切换规则启用状态的回调。</param>
    public GradeNodeViewModel(string key, int depth, Action<GradeNodeViewModel>? toggleEnabled = null)
    { Key = key; Depth = depth; _toggleEnabled = toggleEnabled; }
    /// <summary>
    /// 用于查找或绑定的键。
    /// </summary>
    public string Key { get; }
    /// <summary>
    /// 层级深度。
    /// </summary>
    public int Depth
    {
        get;
        private set
        {
            if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(Indent));
        }
    }
    /// <summary>
    /// 整行按层级缩进；标题与属性在模板内预留相同的展开箭头位置。
    /// </summary>
    public Thickness Indent => new(Depth * 16, 2, 0, 2);
    /// <summary>
    /// 配置定义。
    /// </summary>
    public GradeMetricDefinition? Definition { get; private set; }
    /// <summary>
    /// 是否为叶子节点。
    /// </summary>
    public bool IsLeaf => Definition is not null;
    /// <summary>
    /// 是否分组。
    /// </summary>
    public bool IsGroup => !IsLeaf;
    /// <summary>
    /// 属性元数据名称。
    /// </summary>
    public string PropertyName { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 显示名称。
    /// </summary>
    public string DisplayName { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 当前选择标签。
    /// </summary>
    public string SelectionLabel => Definition?.SelectionLabel ?? DisplayName;
    /// <summary>
    /// 未自定义时的默认条件标识。
    /// </summary>
    public string DefaultIdentifier => Definition?.DefaultIdentifier ?? "";
    /// <summary>
    /// 属性元数据路径。
    /// </summary>
    public string PropertyPath => Definition?.PropertyPath ?? PropertyName;
    /// <summary>
    /// 子级对象集合。
    /// </summary>
    public ObservableCollection<GradeNodeViewModel> Children { get; } = new();
    /// <summary>
    /// 分组默认折叠，用户点击后切换展开状态。
    /// </summary>
    public bool IsExpanded { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 展开或折叠箭头。
    /// </summary>
    public string Chevron => IsExpanded ? "⌄" : "›";
    /// <summary>
    /// 是否启用。
    /// </summary>
    public bool IsEnabled { get; set { if (SetProperty(ref field, value)) _toggleEnabled?.Invoke(this); } }
    /// <summary>
    /// 更新当前对象的显示或运行状态。
    /// </summary>
    /// <param name="definition">配置定义。</param>
    public void Update(GradeMetricDefinition definition)
    {
        Depth = definition.PointKey is null ? 1 : 2;
        Definition = definition; PropertyName = definition.PropertyName; DisplayName = definition.DisplayName;
        foreach (var name in new[] { nameof(IsLeaf), nameof(IsGroup), nameof(SelectionLabel), nameof(DefaultIdentifier), nameof(PropertyPath) }) RaisePropertyChanged(name);
    }
    /// <summary>
    /// 设置分组。
    /// </summary>
    /// <param name="name">名称。</param>
    /// <param name="display">界面说明文字。</param>
    public void SetGroup(string name, string display) { PropertyName = name; DisplayName = display; }
    /// <summary>
    /// 切换当前选项的状态。
    /// </summary>
    public void Toggle() { IsExpanded = !IsExpanded; RaisePropertyChanged(nameof(Chevron)); }
}
