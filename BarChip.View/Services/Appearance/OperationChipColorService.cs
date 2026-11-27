using System.IO;
using System.Windows;
using System.Windows.Media;
using BarChip.View.Conditions;
using FileOperation;
using Prism.Mvvm;

namespace BarChip.View.Services.Appearance;

public enum ChipResultColorState { Pending, Ng, Pass }

/// <summary>统一读取、保存 Chip 背景色，并让芯片条与弹出网格共享同一套配色。</summary>
public sealed class OperationChipColorService : BindableBase
{
    public static OperationChipColorService Shared { get; } = new();
    private readonly string _storageKey;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _initialized;
    private bool _loadSucceeded = true;
    private ChipResultColorSettings _settings = new();
    private Brush _pendingBackground = BrushFor("#303030"), _ngBackground = BrushFor(ChipResultColorSettings.DefaultNgColor), _passBackground = BrushFor(ChipResultColorSettings.DefaultPassColor);
    private Brush _pendingForeground = Brushes.WhiteSmoke, _ngForeground = Brushes.WhiteSmoke, _passForeground = Brushes.WhiteSmoke;

    /// <param name="storageKey">默认保存到用户显示偏好；临时验证可传入绝对临时文件路径。</param>
    public OperationChipColorService(string storageKey = "OperationChipColors") => _storageKey = storageKey;

    public ChipResultColorSettings Settings => _settings;
    public Brush PendingBackground => _settings.PendingColor is null
        ? Application.Current?.TryFindResource("ControlBrush") as Brush ?? _pendingBackground : _pendingBackground;
    public Brush NgBackground => _ngBackground;
    public Brush PassBackground => _passBackground;
    public Brush PendingForeground => _settings.PendingColor is null
        ? Application.Current?.TryFindResource("TextPrimaryBrush") as Brush ?? _pendingForeground : _pendingForeground;
    public Brush NgForeground => _ngForeground;
    public Brush PassForeground => _passForeground;

    public async Task<bool> InitializeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_initialized) return _loadSucceeded;
            var settings = new ChipResultColorSettings();
            try
            {
                var saved = await LocalStorage.Instance.GetAsync<ChipResultColorSettings>(_storageKey);
                if (saved is not null)
                {
                    if (!saved.IsValid()) throw new InvalidDataException("Invalid Chip result colors.");
                    settings = saved;
                }
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                // 读取失败仍允许用户重新选色保存；不覆盖失败文件，也不阻塞生产页。
                _loadSucceeded = false;
            }
            await OnUiAsync(() => Apply(settings));
            _initialized = true;
            return _loadSucceeded;
        }
        finally { _gate.Release(); }
    }

    public async Task<bool> SetColorAsync(ChipResultColorState state, string color)
    {
        if (!ChipResultColorSettings.IsValidColor(color)) throw new ArgumentException("Expected an opaque #RRGGBB color.", nameof(color));
        await InitializeAsync();
        await _gate.WaitAsync();
        try
        {
            var next = state switch
            {
                ChipResultColorState.Pending => _settings with { PendingColor = color.ToUpperInvariant() },
                ChipResultColorState.Ng => _settings with { NgColor = color.ToUpperInvariant() },
                ChipResultColorState.Pass => _settings with { PassColor = color.ToUpperInvariant() },
                _ => throw new ArgumentOutOfRangeException(nameof(state))
            };
            return await SaveAndApplyAsync(next);
        }
        finally { _gate.Release(); }
    }

    /// <summary>一次保存完整默认快照，不能用三次单色保存造成部分恢复。</summary>
    public async Task<bool> RestoreDefaultsAsync()
    {
        await InitializeAsync();
        await _gate.WaitAsync();
        try { return await SaveAndApplyAsync(new ChipResultColorSettings()); }
        finally { _gate.Release(); }
    }

    // 调用方已持有 _gate。先保存，再统一通知所有芯片条和网格更新。
    private async Task<bool> SaveAndApplyAsync(ChipResultColorSettings next)
    {
        try
        {
            if (!await LocalStorage.Instance.WriteAsync(_storageKey, next)) return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
        await OnUiAsync(() => Apply(next));
        _loadSucceeded = true;
        return true;
    }

    public Brush GetBackground(string? verdict) => GetState(verdict) switch
    {
        ChipResultColorState.Ng => NgBackground,
        ChipResultColorState.Pass => PassBackground,
        _ => PendingBackground
    };

    public Brush GetForeground(string? verdict) => GetState(verdict) switch
    {
        ChipResultColorState.Ng => NgForeground,
        ChipResultColorState.Pass => PassForeground,
        _ => PendingForeground
    };

    public static ChipResultColorState GetState(string? verdict)
        => string.Equals(verdict, "NG", StringComparison.OrdinalIgnoreCase) ? ChipResultColorState.Ng
         : string.Equals(verdict, "OK", StringComparison.OrdinalIgnoreCase) || string.Equals(verdict, "Pass", StringComparison.OrdinalIgnoreCase) ? ChipResultColorState.Pass
         : ChipResultColorState.Pending;

    private void Apply(ChipResultColorSettings settings)
    {
        _settings = settings;
        // 还原最初普通 Chip 的主题背景；自定义时才固定为用户选择的 RGB。
        _pendingBackground = settings.PendingColor is { } pending ? BrushFor(pending)
            : Application.Current?.TryFindResource("ControlBrush") as Brush ?? BrushFor("#303030");
        _ngBackground = BrushFor(settings.NgColor);
        _passBackground = BrushFor(settings.PassColor);
        _pendingForeground = settings.PendingColor is { } textColor ? TextFor(textColor)
            : Application.Current?.TryFindResource("TextPrimaryBrush") as Brush ?? Brushes.WhiteSmoke;
        _ngForeground = TextFor(settings.NgColor);
        _passForeground = TextFor(settings.PassColor);
        foreach (var property in new[] { nameof(Settings), nameof(PendingBackground), nameof(NgBackground), nameof(PassBackground), nameof(PendingForeground), nameof(NgForeground), nameof(PassForeground) })
            RaisePropertyChanged(property);
    }

    private static Brush BrushFor(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private static Brush TextFor(string hex)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        static double Linear(byte channel) => channel / 255d <= .04045 ? channel / 255d / 12.92 : Math.Pow((channel / 255d + .055) / 1.055, 2.4);
        var luminance = .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
        return luminance > .179 ? Brushes.Black : Brushes.WhiteSmoke;
    }

    private static Task OnUiAsync(Action action)
    {
        if (Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess()) return dispatcher.InvokeAsync(action).Task;
        action();
        return Task.CompletedTask;
    }
}
