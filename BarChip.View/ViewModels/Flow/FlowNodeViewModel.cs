using BarChip.Flow.Configuration;
using BarChip.Flow.Metadata;
using BarChip.Flow.Runtime;
using System.Windows;
using BarChip.Flow.Actions;
using FlowEngine;

namespace BarChip.View.ViewModels.Flow;

public sealed class FlowNodeViewModel : BarChip.Share.Localization.LocalizedBindableBase
{
    private FlowNodeRunState _runState;
    /// <summary>
    /// 当前运行状态。
    /// </summary>
    public FlowNodeRunState RunState
    {
        get => _runState;
        set { if (SetProperty(ref _runState, value)) RaisePropertyChanged(nameof(Subtitle)); }
    }
    /// <summary>
    /// 副标题。
    /// </summary>
    [Language.LocalizedProperty] public string Subtitle => RunState == FlowNodeRunState.None ? ModeLabel : FlowRunStepViewModel.StateText(RunState);
    private readonly Action _changed;
    private readonly ActionCatalog? _catalog;
    /// <summary>
    /// 型号或编辑模型。
    /// </summary>
    public FlowNode Model { get; }
    /// <summary>
    /// 类型或设备的元数据描述。
    /// </summary>
    public FlowActionDescriptor? Descriptor { get; private set; }
    /// <summary>
    /// 输入值。
    /// </summary>
    public FlowPortViewModel Input { get; }
    /// <summary>
    /// 输出值。
    /// </summary>
    public FlowPortViewModel Output { get; }

    public FlowPortViewModel NegativeOutput { get; }
    public FlowPortViewModel ErrorOutput { get; }
    public IReadOnlyList<FlowPortViewModel> Outputs => !HasOutput ? Array.Empty<FlowPortViewModel>()
        : IsBoundary || Descriptor?.Metadata.SingleSuccessOutput == true ? new[] { Output }
        : Descriptor?.Metadata.IsCondition == true ? new[] { Output, NegativeOutput, ErrorOutput } : new[] { Output, ErrorOutput };
    public FlowPortViewModel OutputFor(FlowOutput output) => output switch
    {
        FlowOutput.ConditionNotMet => NegativeOutput, FlowOutput.Error => ErrorOutput, _ => Output
    };

    public bool IsCondition => IsAction && Descriptor?.Metadata.IsCondition == true;
    /// <summary>
    /// 配置参数。
    /// </summary>
    public IReadOnlyList<FlowParameterViewModel> Parameters { get; private set; }
    /// <summary>
    /// 可用于开始或结束节点的动作。
    /// </summary>
    public IReadOnlyList<KeyValuePair<string, string>> BoundaryActions { get; }
    /// <summary>
    /// 是否具有输入值。
    /// </summary>
    public bool HasInput => Model.Kind != FlowNodeKind.Start;
    /// <summary>
    /// 是否具有输出值。
    /// </summary>
    public bool HasOutput => Model.Kind != FlowNodeKind.End;
    /// <summary>
    /// 是否流程动作。
    /// </summary>
    public bool IsAction => Model.Kind == FlowNodeKind.Action;
    /// <summary>
    /// 是否为开始或结束节点。
    /// </summary>
    public bool IsBoundary => Model.Kind is FlowNodeKind.Start or FlowNodeKind.End;
    /// <summary>
    /// 引用的对象是否缺失。
    /// </summary>
    public bool IsMissing => Descriptor is null;
    /// <summary>
    /// 是否支持脚本执行。
    /// </summary>
    public bool SupportsScript => IsBoundary || Descriptor?.SupportsScript == true;
    /// <summary>
    /// 描述信息。
    /// </summary>
    [Language.LocalizedProperty] public string Description => IsMissing ? Language.LangService.Instance.GetValue("UiChooseAvailableFlowAction")
        : IsBoundary ? (Model.Kind == FlowNodeKind.Start ? Language.LangService.Instance.GetValue("UiRunTheStartHandlerBeforeSubsequentSteps") : Language.LangService.Instance.GetValue("UiRunsWhenTheEndNodeIsReachedNormallySkipped"))
            + (Descriptor is null ? Language.LangService.Instance.GetValue("UiBindAnActionOrWriteACScript") : "\n" + FlowActionLibraryItemViewModel.Describe(Descriptor))
        : Descriptor is null ? "" : FlowActionLibraryItemViewModel.Describe(Descriptor);
    /// <summary>
    /// 流程执行提示。
    /// </summary>
    [Language.LocalizedProperty] public string ExecutionHint => IsBoundary ? Language.LangService.Instance.GetValue("UiBuiltInLogicRunsStartActionEndActionByDefaultA")
        : Language.LangService.Instance.GetValue("UiSelectingAScriptSkipsTheOriginalActionLogic");
    /// <summary>
    /// 图标资源。
    /// </summary>
    public FlowActionIconSource Icon => Model.Kind switch
    {
        FlowNodeKind.Start => FlowActionIconSource.Start,
        FlowNodeKind.End => FlowActionIconSource.End,
        _ => FlowActionIconSource.For(Descriptor)
    };
    /// <summary>
    /// 可选运行模式。
    /// </summary>
    public static IReadOnlyList<KeyValuePair<FlowExecutionMode, string>> Modes { get; } = new[]
    {
        new KeyValuePair<FlowExecutionMode, string>(FlowExecutionMode.BuiltIn, Language.LangService.Instance.GetValue("UiBuiltInLogic")),
        new KeyValuePair<FlowExecutionMode, string>(FlowExecutionMode.Script, Language.LangService.Instance.GetValue("UiCScript"))
    };
    /// <summary>
    /// 执行或显示模式标签。
    /// </summary>
    [Language.LocalizedProperty] public string ModeLabel => Mode == FlowExecutionMode.Script ? Language.LangService.Instance.GetValue("UiCScript")
        : IsBoundary ? Descriptor?.Name ?? (IsMissing ? Language.LangService.Instance.GetValue("UiMissingAction") : Language.LangService.Instance.GetValue("UiNoHandlerConfigured")) : Language.LangService.Instance.GetValue("UiBuiltInLogic");
    /// <summary>
    /// 初始化 FlowNodeViewModel 实例。
    /// </summary>
    /// <param name="model">型号或编辑模型。</param>
    /// <param name="descriptor">类型或设备的元数据描述。</param>
    /// <param name="changed">状态变化后的回调。</param>
    /// <param name="catalog">动作或配置目录。</param>
    public FlowNodeViewModel(FlowNode model, FlowActionDescriptor? descriptor, Action changed, ActionCatalog? catalog = null,
        FlowActionScope actionScope = FlowActionScope.Station)
    {
        Model = model; Descriptor = descriptor; _changed = changed; _catalog = catalog;
        Model.Parameters ??= new();
        Input = new(this, true); Output = new(this, false);
        NegativeOutput = new(this, false, FlowOutput.ConditionNotMet);
        ErrorOutput = new(this, false, FlowOutput.Error);
        Parameters = descriptor?.Parameters.Select(p => new FlowParameterViewModel(model, descriptor!, p, ParameterChanged)).ToArray()
            ?? Array.Empty<FlowParameterViewModel>();
        var options = new List<KeyValuePair<string, string>>();
        var defaultId = model.Kind == FlowNodeKind.Start ? StartAction.Id : EndAction.Id;
        if (catalog is not null) options.AddRange(catalog.Actions.Where(a => a.SupportsScope(actionScope) && (!a.IsBoundary || a.Id == defaultId)
                && !a.Metadata.IsCondition)
            .Select(a => new KeyValuePair<string, string>(a.Id, a.Name)));
        if (IsBoundary && options.All(o => o.Key != model.GetActionId()))
            options.Add(new(model.GetActionId(), descriptor?.SupportsScope(actionScope) == true
                ? descriptor.Name : Language.LangService.Instance.Format("UiNotFound0", model.GetActionId())));
        BoundaryActions = options;
    }
    /// <summary>
    /// 开始或结束节点所选的 Action 标识。
    /// </summary>
    public string BoundaryActionId
    {
        get => Model.GetActionId();
        set
        {
            if (!IsBoundary || value is null) return;
            if (string.IsNullOrWhiteSpace(value)) value = Model.Kind == FlowNodeKind.Start ? StartAction.Id : EndAction.Id;
            if (Model.GetActionId() == value) return;
            Model.ActionId = value;
            Descriptor = _catalog?.Find(value);
            Model.Parameters.Clear();
            if (Descriptor is not null)
                foreach (var parameter in Descriptor.Parameters) Model.Parameters[parameter.Key] = parameter.DefaultText;
            Parameters = Descriptor?.Parameters.Select(p => new FlowParameterViewModel(Model, Descriptor!, p, ParameterChanged)).ToArray()
                ?? Array.Empty<FlowParameterViewModel>();
            foreach (var property in new[] { nameof(BoundaryActionId), nameof(Descriptor), nameof(Parameters), nameof(IsMissing),
                         nameof(Description), nameof(ModeLabel), nameof(Subtitle) }) RaisePropertyChanged(property);
            _changed();
        }
    }

    private void ParameterChanged()
    {
        foreach (var parameter in Parameters) parameter.RefreshState();
        _changed();
    }

    /// <summary>
    /// 名称。
    /// </summary>
    public string Name
    {
        get => Model.Name;
        set { if (Model.Name == value) return; Model.Name = value; RaisePropertyChanged(); _changed(); }
    }
    /// <summary>
    /// 节点在画布中的位置。
    /// </summary>
    public Point Location
    {
        get => new(Model.X, Model.Y);
        set
        {
            if (Location == value || !double.IsFinite(value.X) || !double.IsFinite(value.Y)) return;
            Model.X = value.X; Model.Y = value.Y; RaisePropertyChanged(); _changed();
        }
    }
    /// <summary>
    /// 执行或显示模式。
    /// </summary>
    public FlowExecutionMode Mode
    {
        get => Model.Mode;
        set
        {
            if (Model.Mode == value) return;
            Model.Mode = value; RaisePropertyChanged(); RaisePropertyChanged(nameof(ModeLabel)); RaisePropertyChanged(nameof(Subtitle)); _changed();
        }
    }
    /// <summary>
    /// 节点使用的 C# 脚本文本。
    /// </summary>
    public string Script
    {
        get => Model.Script;
        set { if (Model.Script == value) return; Model.Script = value; RaisePropertyChanged(); _changed(); }
    }
    /// <summary>
    /// 宽度。
    /// </summary>
    public double Width
    {
        get => double.IsFinite(Model.Width) ? Math.Clamp(Model.Width, 160, 720) : 192;
        set { if (!double.IsFinite(value)) return; value = Math.Clamp(value, 160, 720); if (Width == value) return; Model.Width = value; RaisePropertyChanged(); _changed(); }
    }
    /// <summary>
    /// 节点高度，缩放尺寸时为底部异常出口保留完整显示空间。
    /// </summary>
    public double Height
    {
        get => double.IsFinite(Model.Height) ? Math.Clamp(Model.Height, FlowNode.MinimumHeight, 400) : FlowNode.MinimumHeight;
        set { if (!double.IsFinite(value)) return; value = Math.Clamp(value, FlowNode.MinimumHeight, 400); if (Height == value) return; Model.Height = value; RaisePropertyChanged(); _changed(); }
    }
}
