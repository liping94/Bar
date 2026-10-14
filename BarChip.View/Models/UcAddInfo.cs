using BarChip.View.Enums;

namespace BarChip.View.Models;

public class UcAddInfo
{
    /// <summary>
    /// 添加控件的显示名称
    /// </summary>
    public string? Title { get; set; }
    /// <summary>
    /// 添加控件的类型
    /// </summary>
    public CtrlType Type { get; set; }
}