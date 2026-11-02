using System.Globalization;
using BarChip.Common.Models;
using Prism.Mvvm;

namespace BarChip.View.ViewModels.Calibration;

public sealed class CalibrationWavelengthEditorViewModel : BindableBase
{
    /// <summary>
    /// 初始化 CalibrationWavelengthEditorViewModel 实例。
    /// </summary>
    /// <param name="point">测量点。</param>
    /// <param name="ordinal">显示序号。</param>
    /// <param name="value">待处理的值。</param>
    /// <param name="changed">状态变化后的回调。</param>
    internal CalibrationWavelengthEditorViewModel(ConditionBaseItem point, int ordinal, double value, Action changed)
    {
        Point = point; PointId = point.PointId; Ordinal = ordinal;
        Offset = new(point.PointId.ToString("N"), "CalWavelengthOffsets", "nm", value, false, changed);
    }
    /// <summary>
    /// 测量点。
    /// </summary>
    public ConditionBaseItem Point { get; private set; }
    /// <summary>
    /// 测量点的稳定标识。
    /// </summary>
    public Guid PointId { get; }
    /// <summary>
    /// 显示序号。
    /// </summary>
    public int Ordinal { get; private set => SetProperty(ref field, value); }
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name => Point.Name ?? "";
    /// <summary>
    /// 测试条件的显示文本。
    /// </summary>
    public string ConditionText => Point is CustomConditionItem single
        ? (Point is SingleConditionWithIth { IthEnable: true } ? "Ith + " : "") + single.Value.ToString("G", CultureInfo.CurrentCulture)
            + (Point.AddFunItem?.AddMode == Common.Enums.FuncAddMode.SpecifiedPower ? " mW" : " mA")
        : "";
    /// <summary>
    /// 跳过的记录数。
    /// </summary>
    public CalibrationNumberViewModel Offset { get; }
    /// <summary>
    /// 刷新界面或缓存中的当前状态。
    /// </summary>
    /// <param name="point">测量点。</param>
    /// <param name="ordinal">显示序号。</param>
    internal void Refresh(ConditionBaseItem point, int ordinal)
    {
        Point = point; Ordinal = ordinal; RaisePropertyChanged(nameof(Name)); RaisePropertyChanged(nameof(ConditionText));
    }
}
