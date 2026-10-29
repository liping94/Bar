using System.ComponentModel;

namespace BarChip.Language;

/// <summary>用于属性目录的资源标题；只改变显示名，不改变属性路径或导出 ID。</summary>
public sealed class LocalizedDisplayNameAttribute(string key) : DisplayNameAttribute
{
    public override string DisplayName => LangService.Instance.GetValue(key);
}
