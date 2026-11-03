namespace FlowEngine;

/// <summary>
/// 为 Action 提供流程元数据、业务数据、暂停控制和日志能力。
/// </summary>
public interface IProcessContext
{
    /// <summary>
    /// 获取当前流程定义。
    /// </summary>
    ProcessDefinition Process { get; }

    /// <summary>
    /// 获取当前工位定义。
    /// </summary>
    StationDefinition Station { get; }

    /// <summary>
    /// 获取当前执行的 Action。
    /// </summary>
    IFlowAction Action { get; }

    /// <summary>当前流程是否已请求正常提前结束。动作中的内层循环也应检查此状态。</summary>
    bool IsEndRequested { get; }

    /// <summary>请求结束当前流程。调用后应返回，执行器会跳过余下步骤并执行结束处理。</summary>
    void EndFlow(string reason);

    /// <summary>当前节点选择的出口，默认正常出口。</summary>
    FlowOutput SelectedOutput { get; }

    /// <summary>为当前节点选择正常或条件不满足出口。</summary>
    void SelectOutput(FlowOutput output);

    /// <summary>进入异常恢复路线时保留的原始异常。</summary>
    Exception? LastError { get; }

    /// <summary>
    /// 按类型获取当前流程实例的业务数据。
    /// </summary>
    /// <returns>强类型业务数据对象。</returns>
    /// <typeparam name="TData">业务数据类型。</typeparam>
    TData GetData<TData>()
        where TData : class;

    /// <summary>
    /// 按类型读取流程级公共配置。
    /// </summary>
    /// <returns>强类型公共配置对象。</returns>
    /// <typeparam name="TSettings">公共配置类型。</typeparam>
    TSettings GetCommonSettings<TSettings>()
        where TSettings : class;

    /// <summary>
    /// 按类型读取当前工位级配置。
    /// </summary>
    /// <returns>强类型工位配置对象。</returns>
    /// <typeparam name="TSettings">工位配置类型。</typeparam>
    TSettings GetStationSettings<TSettings>()
        where TSettings : class;

    /// <summary>
    /// 等待流程暂停状态解除。
    /// </summary>
    /// <param name="cancellationToken">流程终止令牌。</param>
    /// <returns>表示等待过程的异步任务。</returns>
    Task WaitIfPausedAsync(CancellationToken cancellationToken);

    /// <summary>
    /// 写入一条流程日志。
    /// </summary>
    /// <param name="message">日志内容。</param>
    /// <param name="level">日志级别。</param>
    /// <param name="exception">可选异常。</param>
    void Log(
        string message,
        FlowLogLevel level = FlowLogLevel.Information,
        Exception? exception = null);
}

/// <summary>
/// 一次流程执行期间使用的强类型上下文。 每个流程实例都有独立的上下文和业务数据对象。
/// </summary>
/// <typeparam name="TData">业务数据类型。</typeparam>
public sealed class ProcessContext<TData> : IProcessContext
    where TData : class
{
    private readonly ProcessExecutionControl _control;

    /// <summary>
    /// 初始化 ProcessContext 实例。
    /// </summary>
    /// <param name="process">流程定义。</param>
    /// <param name="station">工位。</param>
    /// <param name="action">流程动作。</param>
    /// <param name="data">运行数据。</param>
    /// <param name="commonSettings">流程公共配置。</param>
    /// <param name="stationSettings">工位配置。</param>
    /// <param name="control">流程控制器。</param>
    /// <param name="logger">日志记录器。</param>
    internal ProcessContext(
        ProcessDefinition process,
        StationDefinition station,
        IFlowAction action,
        TData data,
        object? commonSettings,
        object? stationSettings,
        ProcessExecutionControl control,
        IFlowLogger logger)
    {
        Process = process;
        Station = station;
        Action = action;
        Data = data;
        _commonSettings = commonSettings;
        _stationSettings = stationSettings;
        _control = control;
        Logger = logger;
    }

    /// <summary>
    /// 获取当前流程定义。
    /// </summary>
    public ProcessDefinition Process { get; }

    /// <summary>
    /// 获取当前工位定义。
    /// </summary>
    public StationDefinition Station { get; }

    /// <summary>
    /// 获取当前执行的 Action。
    /// </summary>
    public IFlowAction Action { get; }

    public bool IsEndRequested => _control.IsEndRequested;

    public void EndFlow(string reason) => _control.RequestEnd(reason);

    public FlowOutput SelectedOutput { get; private set; }

    public Exception? LastError => null;

    public void SelectOutput(FlowOutput output)
    {
        if (output != FlowOutput.Success && output != FlowOutput.ConditionNotMet)
            throw new ArgumentOutOfRangeException(nameof(output), "异常出口由执行器处理。");
        SelectedOutput = output;
    }

    /// <summary>
    /// 获取当前流程实例的强类型业务数据。 所有 Action 在同一个流程实例内共享此对象。
    /// </summary>
    public TData Data { get; }

    /// <summary>
    /// 获取当前流程使用的日志记录器。
    /// </summary>
    public IFlowLogger Logger { get; }

    /// <summary>
    /// 获取当前流程的业务数据。
    /// </summary>
    /// <returns>当前流程中指定类型的业务数据。</returns>
    public TRequestedData GetData<TRequestedData>()
        where TRequestedData : class
    {
        if (Data is TRequestedData typedData)
        {
            return typedData;
        }

        throw new InvalidOperationException(
            $"当前流程业务数据实际类型是“{typeof(TData).FullName}”，" +
            $"无法读取为“{typeof(TRequestedData).FullName}”。");
    }

    /// <summary>
    /// 获取流程级公共配置。
    /// </summary>
    /// <returns>指定类型的配置对象。</returns>
    public TSettings GetCommonSettings<TSettings>()
        where TSettings : class
    {
        return GetSettings<TSettings>(
            _commonSettings,
            "流程级公共配置",
            typeof(TSettings));
    }

    /// <summary>
    /// 获取当前工位配置。
    /// </summary>
    /// <returns>指定类型的配置对象。</returns>
    public TSettings GetStationSettings<TSettings>()
        where TSettings : class
    {
        return GetSettings<TSettings>(
            _stationSettings,
            "工位级配置",
            typeof(TSettings));
    }

    /// <summary>
    /// 等待暂停状态解除，并响应取消请求。
    /// </summary>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public Task WaitIfPausedAsync(CancellationToken cancellationToken)
    {
        return _control.WaitIfPausedAsync(cancellationToken);
    }

    /// <summary>
    /// 记录一条运行日志。
    /// </summary>
    /// <param name="message">提示或日志消息。</param>
    /// <param name="level">日志级别。</param>
    /// <param name="exception">本次操作的异常。</param>
    public void Log(
        string message,
        FlowLogLevel level = FlowLogLevel.Information,
        Exception? exception = null)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            throw new ArgumentException(
                "日志内容不能为空。",
                nameof(message));
        }

        Logger.Log(new FlowLogEntry(
            DateTimeOffset.Now,
            level,
            message,
            exception));
    }

    /// <summary>
    /// 获取配置参数。
    /// </summary>
    /// <param name="settings">配置参数。</param>
    /// <param name="settingsName">配置参数名称。</param>
    /// <param name="expectedType">预期的数据类型。</param>
    /// <returns>指定类型的配置对象。</returns>
    private TSettings GetSettings<TSettings>(
        object? settings,
        string settingsName,
        Type expectedType)
        where TSettings : class
    {
        if (settings is null)
        {
            throw new InvalidOperationException(
                $"流程“{Process.Name}”没有配置{settingsName}，" +
                $"但 Action“{Action.Name}”需要类型“{expectedType.FullName}”。");
        }

        if (settings is TSettings typedSettings)
        {
            return typedSettings;
        }

        throw new InvalidOperationException(
            $"流程“{Process.Name}”的{settingsName}实际类型是“{settings.GetType().FullName}”，" +
            $"但 Action“{Action.Name}”需要类型“{expectedType.FullName}”。");
    }

    private readonly object? _commonSettings;
    private readonly object? _stationSettings;
}
