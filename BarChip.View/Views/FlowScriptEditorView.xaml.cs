using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using BarChip.Flow;
using BarChip.Language;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using Microsoft.Web.WebView2.Core;

namespace BarChip.View.Views;

public partial class FlowScriptEditorView : UserControl, IDisposable
{
    private const string EditorHost = "flow-editor.local";
    private readonly CSharpScriptService _scripts;
    private readonly ThemeService _theme;
    private readonly string? _userDataFolder;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Dictionary<Guid, TaskCompletionSource<(string Text, int Revision)>> _requests = new();
    private readonly TaskCompletionSource<bool> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _closed;
    private bool _initialized;
    private FrameworkElement? _dialogHost;
    private Size? _restoreSize;
    private IReadOnlyList<FlowScriptDiagnostic>? _diagnostics;
    private int _diagnosticRevision;
    /// <summary>
    /// 数据来源文本。
    /// </summary>
    public string SourceText { get; private set; }
    /// <summary>
    /// 当前对话框的视图模型。
    /// </summary>
    public FlowScriptEditorViewModel DialogModel { get; }
    /// <summary>
    /// 脚本编辑器是否已就绪。
    /// </summary>
    internal Task<bool> EditorReady => _ready.Task;

    /// <summary>
    /// 初始化 FlowScriptEditorView 实例。
    /// </summary>
    /// <param name="scripts">C# 脚本服务。</param>
    /// <param name="theme">主题。</param>
    /// <param name="source">数据来源。</param>
    /// <param name="usage">参数或设备的使用场景。</param>
    /// <param name="title">标题。</param>
    /// <param name="userDataFolder">WebView2 用户数据目录。</param>
    public FlowScriptEditorView(CSharpScriptService scripts, ThemeService theme, string source, string usage, string? title = null,
        string? userDataFolder = null)
    {
        InitializeComponent();
        _scripts = scripts; _theme = theme; _userDataFolder = userDataFolder; SourceText = source ?? "";
        DataContext = DialogModel = new FlowScriptEditorViewModel(title ?? LangService.Instance.GetValue("UiCScript"));
        Usage.Text = LangService.Instance.TranslateMessage(usage);
        Loaded += InitializeEditor;
        Unloaded += (_, _) => Dispose();
        PropertyChangedEventManager.AddHandler(theme, OnThemeChanged, nameof(ThemeService.CurrentTheme));
        WeakEventManager<LangService, EventArgs>.AddHandler(LangService.Instance, nameof(LangService.LanguageChanged), OnLanguageChanged);
    }
    /// <summary>
    /// 初始化 WebView2 中的 Monaco 脚本编辑器。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private async void InitializeEditor(object sender, RoutedEventArgs e)
    {
        if (_initialized) return;
        _initialized = true;
        for (DependencyObject? parent = this; parent is not null; parent = VisualTreeHelper.GetParent(parent))
            if (parent is HandyControl.Controls.Dialog dialog) { _dialogHost = dialog; break; }
        if (_dialogHost is not null)
        {
            _dialogHost.SizeChanged += HostSizeChanged;
            FitHost();
        }
        try
        {
            var folder = Path.Combine(System.AppContext.BaseDirectory, "FlowEditorWeb", "dist");
            if (!File.Exists(Path.Combine(folder, "index.html"))) throw new FileNotFoundException(BarChip.Language.LangService.Instance.GetValue("UiLocalMonacoAssetsAreMissingPublishTheCompleteApplication"));
            var profile = _userDataFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pss", "FlowEditorWebView");
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: profile);
            if (_closed) return;
            await Browser.EnsureCoreWebView2Async(environment);
            if (_closed) return;
            Browser.CoreWebView2.SetVirtualHostNameToFolderMapping(EditorHost, folder, CoreWebView2HostResourceAccessKind.DenyCors);
            Browser.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            Browser.CoreWebView2.Settings.AreDevToolsEnabled = false;
            Browser.CoreWebView2.WebMessageReceived += OnMessage;
            Browser.CoreWebView2.NavigationStarting += (_, args) =>
            { if (!Uri.TryCreate(args.Uri, UriKind.Absolute, out var uri) || uri.Host != EditorHost) args.Cancel = true; };
            Browser.CoreWebView2.NewWindowRequested += (_, args) => args.Handled = true;
            Browser.CoreWebView2.NavigationCompleted += (_, args) =>
            { if (!args.IsSuccess) ShowUnavailable(BarChip.Language.LangService.Instance.Format("UiEditorLoadFailed0", args.WebErrorStatus)); };
            Browser.Source = new Uri($"https://{EditorHost}/index.html");
        }
        catch (WebView2RuntimeNotFoundException) { ShowUnavailable(BarChip.Language.LangService.Instance.GetValue("UiMicrosoftEdgeWebView2RuntimeIsNotInstalledInstallIt")); }
        catch (Exception ex) { if (!_closed) ShowUnavailable(BarChip.Language.LangService.Instance.Format("UiCannotOpenScriptEditor0TheOriginalScriptIs", BarChip.Language.LangService.Instance.TranslateMessage(ex.Message))); }
    }
    /// <summary>
    /// 显示脚本编辑器初始化失败的原因。
    /// </summary>
    /// <param name="message">提示或日志消息。</param>
    private void ShowUnavailable(string message)
    {
        Diagnostics.Text = message;
        _ready.TrySetResult(false);
        CheckButton.IsEnabled = ApplyButton.IsEnabled = false;
    }
    /// <summary>
    /// 向网页脚本编辑器发送结构化消息。
    /// </summary>
    /// <param name="message">提示或日志消息。</param>
    private void Post(object message)
    {
        if (!_closed && Browser.CoreWebView2 is { } core)
            core.PostWebMessageAsJson(JsonSerializer.Serialize(message));
    }
    /// <summary>
    /// 处理网页脚本编辑器发送的消息。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (_closed || !Uri.TryCreate(e.Source, UriKind.Absolute, out var source) || source.Host != EditorHost) return;
        try
        {
            using var document = JsonDocument.Parse(e.WebMessageAsJson);
            var message = document.RootElement;
            switch (message.GetProperty("type").GetString())
            {
                case "ready":
                    Post(new { type = "initialize", text = SourceText, dark = _theme.CurrentTheme == ThemeMode.Dark,
                        language = LangService.Instance.CurrentLanguage, strings = EditorStrings() });
                    CheckButton.IsEnabled = ApplyButton.IsEnabled = true;
                    Diagnostics.Text = BarChip.Language.LangService.Instance.GetValue("UiEditorReadyCtrlFToFindCtrlHTo");
                    _ready.TrySetResult(true);
                    break;
                case "text":
                    if (Guid.TryParse(message.GetProperty("requestId").GetString(), out var id) && _requests.Remove(id, out var request))
                        request.TrySetResult((message.GetProperty("text").GetString() ?? "", message.GetProperty("revision").GetInt32()));
                    break;
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        { Diagnostics.Text = BarChip.Language.LangService.Instance.GetValue("UiInvalidEditorMessageCloseAndTryAgain"); }
    }
    /// <summary>
    /// 读取文本内容。
    /// </summary>
    /// <returns>脚本编辑器当前的文本及其修订号。</returns>
    private async Task<(string Text, int Revision)> ReadTextAsync()
    {
        var id = Guid.NewGuid();
        var request = new TaskCompletionSource<(string Text, int Revision)>(TaskCreationOptions.RunContinuationsAsynchronously);
        _requests.Add(id, request);
        Post(new { type = "read", requestId = id });
        try { return await request.Task.WaitAsync(TimeSpan.FromSeconds(5), _lifetime.Token); }
        finally { _requests.Remove(id); }
    }
    /// <summary>
    /// 检查当前对象是否允许继续访问。
    /// </summary>
    /// <returns>异步返回的脚本编译诊断信息集合。</returns>
    internal async Task<IReadOnlyList<FlowScriptDiagnostic>> CheckAsync()
    {
        var (text, revision) = await ReadTextAsync();
        var diagnostics = await Task.Run(() => _scripts.Check(text, _lifetime.Token), _lifetime.Token);
        if (_closed) return diagnostics;
        _diagnostics = diagnostics;
        _diagnosticRevision = revision;
        ShowDiagnostics();
        return diagnostics;
    }

    // 缓存诊断及对应版本，只重画提示，不因切换语言重新执行或覆盖脚本。
    private void ShowDiagnostics()
    {
        if (_diagnostics is not { } diagnostics) return;
        Post(new { type = "diagnostics", revision = _diagnosticRevision, items = diagnostics.Select(item => new
        {
            message = LangService.Instance.TranslateMessage(item.Message), isError = item.IsError, startLine = item.StartLine,
            startColumn = item.StartColumn, endLine = item.EndLine, endColumn = item.EndColumn
        }) });
        Diagnostics.Text = diagnostics.Count == 0 ? BarChip.Language.LangService.Instance.GetValue("UiCompilationPassedScriptWasNotExecuted")
            : string.Join(Environment.NewLine, diagnostics.Select(d => $"{(d.IsError ? BarChip.Language.LangService.Instance.GetValue("UiError") : BarChip.Language.LangService.Instance.GetValue("UiWarning"))} {d.StartLine}:{d.StartColumn}  {LangService.Instance.TranslateMessage(d.Message)}"));
    }
    /// <summary>
    /// 读取脚本文本并执行编译校验。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private async void CheckClick(object sender, RoutedEventArgs e)
    {
        CheckButton.IsEnabled = false;
        try { await CheckAsync(); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!_closed) Diagnostics.Text = BarChip.Language.LangService.Instance.Format("UiCheckFailed0", BarChip.Language.LangService.Instance.TranslateMessage(ex.Message)); }
        finally { if (!_closed) CheckButton.IsEnabled = true; }
    }
    /// <summary>
    /// 捕获已登记公共对象的可导出属性值。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    internal async Task CaptureAsync() => SourceText = (await ReadTextAsync()).Text;
    /// <summary>
    /// 读取脚本编辑器内容并提交到当前节点。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private async void ApplyClick(object sender, RoutedEventArgs e)
    {
        ApplyButton.IsEnabled = false;
        try { await CaptureAsync(); if (!_closed) { DialogModel.Result = SourceText; DialogModel.CloseAction?.Invoke(); } }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!_closed) { Diagnostics.Text = BarChip.Language.LangService.Instance.Format("UiCannotReadEditorContents0", BarChip.Language.LangService.Instance.TranslateMessage(ex.Message)); ApplyButton.IsEnabled = true; } }
    }
    /// <summary>
    /// 在宿主尺寸变化后调整脚本编辑器。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void HostSizeChanged(object sender, SizeChangedEventArgs e) => FitHost();
    /// <summary>
    /// 调整脚本编辑器以适应宿主尺寸。
    /// </summary>
    private void FitHost()
    {
        if (_dialogHost is not { ActualWidth: > 0, ActualHeight: > 0 }) return;
        MaxWidth = Math.Max(320, _dialogHost.ActualWidth - 40);
        MaxHeight = Math.Max(280, _dialogHost.ActualHeight - 40);
        MinWidth = Math.Min(400, MaxWidth); MinHeight = Math.Min(320, MaxHeight);
        if (_restoreSize is not null) { Width = MaxWidth; Height = MaxHeight; }
    }
    /// <summary>
    /// 更新脚本编辑对话框的尺寸。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ResizeDialog(object sender, DragDeltaEventArgs e)
    {
        _restoreSize = null;
        Width = Math.Clamp(ActualWidth + e.HorizontalChange, MinWidth, MaxWidth);
        Height = Math.Clamp(ActualHeight + e.VerticalChange, MinHeight, MaxHeight);
        e.Handled = true;
    }
    /// <summary>
    /// 切换脚本编辑窗口的最大化状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void MaximizeClick(object sender, RoutedEventArgs e)
    {
        if (_restoreSize is { } size)
        { _restoreSize = null; Width = Math.Min(size.Width, MaxWidth); Height = Math.Min(size.Height, MaxHeight); }
        else { _restoreSize = new Size(ActualWidth, ActualHeight); FitHost(); }
    }
    /// <summary>
    /// 在主题变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnThemeChanged(object? sender, PropertyChangedEventArgs e) =>
        Post(new { type = "theme", dark = _theme.CurrentTheme == ThemeMode.Dark });

    // 只更新网页的提示和补全说明，不重置脚本文本、撤销栈或光标。
    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        Post(new { type = "language", language = LangService.Instance.CurrentLanguage, strings = EditorStrings() });
        if (_diagnostics is not null) ShowDiagnostics();
        else Diagnostics.Text = LangService.Instance.TranslateMessage(Diagnostics.Text);
        Usage.Text = LangService.Instance.TranslateMessage(Usage.Text);
    }

    private static object EditorStrings() => new
    {
        title = LangService.Instance.GetValue("UiCScript"),
        message = LangService.Instance.GetValue("ScriptSnippetMessage"),
        acquireDevice = LangService.Instance.GetValue("ScriptAcquireDevice"),
        acquireTwoMeters = LangService.Instance.GetValue("ScriptAcquireTwoMeters"),
        deviceComment = LangService.Instance.GetValue("ScriptDeviceComment"),
        context = LangService.Instance.GetValue("ScriptContext")
    };
    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose()
    {
        if (_closed) return;
        _closed = true; _lifetime.Cancel();
        _ready.TrySetResult(false);
        foreach (var request in _requests.Values) request.TrySetCanceled();
        _requests.Clear();
        PropertyChangedEventManager.RemoveHandler(_theme, OnThemeChanged, nameof(ThemeService.CurrentTheme));
        WeakEventManager<LangService, EventArgs>.RemoveHandler(LangService.Instance, nameof(LangService.LanguageChanged), OnLanguageChanged);
        if (_dialogHost is not null) _dialogHost.SizeChanged -= HostSizeChanged;
        Browser.Dispose();
    }
}
