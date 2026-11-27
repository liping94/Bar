using System.Globalization;
using BarChip.Hardware.Abstractions;
using BarChip.View.Conditions;
using BarChip.View.Models;
using Prism.Mvvm;
using BarChip.Common.Models.Conditions;

namespace BarChip.View.ViewModels.Calibration;

public sealed class TemperatureCalibrationEditorViewModel : BindableBase
{
    private readonly Action _changed;
    /// <summary>
    /// 初始化 TemperatureCalibrationEditorViewModel 实例。
    /// </summary>
    /// <param name="station">工位。</param>
    /// <param name="changed">状态变化后的回调。</param>
    public TemperatureCalibrationEditorViewModel(StationCondition station, Action changed)
    {
        Station = station; _changed = changed;
        station.TemperatureCalibration ??= new();
        Working = new("Working", "TcWorking", "℃", Saved.WorkingTemperature, false, Edited);
        Offset = new("Offset", "TcOffset", "℃", Saved.Offset, false, Edited);
    }
    /// <summary>
    /// 工位。
    /// </summary>
    public StationCondition Station { get; }
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public Guid Id => Station.Id;
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name => Station.Info?.Description ?? "";
    /// <summary>从工位配置读取名称标签颜色。</summary>
    public string LabelColor => Station.Info?.LabelColor ?? StationLabelColors.ForIndex(0);
    /// <summary>
    /// 工作状态。
    /// </summary>
    public CalibrationNumberViewModel Working { get; }
    /// <summary>
    /// 跳过的记录数。
    /// </summary>
    public CalibrationNumberViewModel Offset { get; }
    /// <summary>
    /// 已保存的状态。
    /// </summary>
    public TemperatureCalibrationCondition Saved => Station.TemperatureCalibration;
    /// <summary>
    /// 是否存在未保存的修改。
    /// </summary>
    public bool IsDirty => Working.Value != Saved.WorkingTemperature || Offset.Value != Saved.Offset;
    /// <summary>
    /// 是否正在执行操作。
    /// </summary>
    public bool IsBusy { get; set; }
    /// <summary>
    /// 最近一次设备读数。
    /// </summary>
    public TemperatureControllerReading? Reading { get; set; }
    /// <summary>
    /// 设备读数时间。
    /// </summary>
    public DateTimeOffset? ReadAt { get; set; }
    /// <summary>
    /// 设备是否已连接。
    /// </summary>
    public bool IsConnected { get; set; }
    /// <summary>
    /// 状态说明键。
    /// </summary>
    public string StatusKey => !IsConnected ? "TcUnavailable" : Reading is null ? "TcUnknown" : Reading.OutputEnabled ? "TcOn" : "TcOff";
    /// <summary>
    /// 已保存工作温度的显示文本。
    /// </summary>
    public string SavedWorkingText => Format(Saved.WorkingTemperature);
    /// <summary>
    /// 已保存温度偏移的显示文本。
    /// </summary>
    public string SavedOffsetText => Saved.Offset.ToString("+0.0###;-0.0###;0.0", CultureInfo.CurrentCulture) + " ℃";
    /// <summary>
    /// 当前文本内容。
    /// </summary>
    public string CurrentText => Reading is null ? "—" : Format(Reading.Temperature, false);
    /// <summary>
    /// 设备回读值的显示文本。
    /// </summary>
    public string ReadbackText => Reading is null ? "—" : Format(Reading.Setpoint);
    /// <summary>
    /// 生效配置的显示文本。
    /// </summary>
    public string EffectiveText => Snapshot() is { IsValid: true } value ? Format(value.ControllerSetpoint) : "—";
    /// <summary>
    /// 计算公式。
    /// </summary>
    public string Formula => Snapshot() is { IsValid: true } value
        ? $"{Format(value.WorkingTemperature, false)} {(value.Offset < 0 ? "−" : "+")} {Format(Math.Abs(value.Offset), false)}" : "—";
    /// <summary>
    /// 读数时间的显示文本。
    /// </summary>
    public string ReadTimeText => ReadAt?.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture) ?? "—";
    /// <summary>
    /// 创建当前数据的快照。
    /// </summary>
    /// <returns>当前对象的副本。</returns>
    public TemperatureCalibrationCondition? Snapshot() => Working.Value is double working && Offset.Value is double offset
        ? new() { WorkingTemperature = working, Offset = offset } : null;
    /// <summary>
    /// 接受编辑结果并更新保存基线。
    /// </summary>
    public void Accept()
    {
        Working.Accept(Saved.WorkingTemperature); Offset.Accept(Saved.Offset); Refresh();
    }
    /// <summary>
    /// 标记编辑内容变化并刷新相关状态。
    /// </summary>
    private void Edited() { Refresh(); _changed(); }
    /// <summary>
    /// 刷新界面或缓存中的当前状态。
    /// </summary>
    internal void Refresh()
    {
        foreach (var name in new[] { nameof(Name), nameof(LabelColor), nameof(IsDirty), nameof(SavedWorkingText), nameof(SavedOffsetText), nameof(EffectiveText),
            nameof(Formula), nameof(CurrentText), nameof(ReadbackText), nameof(ReadTimeText), nameof(StatusKey) }) RaisePropertyChanged(name);
    }
    /// <summary>
    /// 将数值转换为界面或协议要求的文本。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <param name="unit">数值单位。</param>
    /// <returns>按当前格式生成的显示文本。</returns>
    private static string Format(double value, bool unit = true) => value.ToString("0.0###", CultureInfo.CurrentCulture) + (unit ? " ℃" : "");
}
