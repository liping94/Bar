using System.Collections.ObjectModel;
using BarChip.Language.Models;

namespace BarChip.Language;

public class LanguageConst
{
    private static readonly Lazy<LanguageConst> Lazy = new Lazy<LanguageConst>(() => new LanguageConst());
    /// <summary>
    /// 共享实例。
    /// </summary>
    public static LanguageConst Instance => Lazy.Value;
    
    /// <summary>
    /// 可用语言列表。
    /// </summary>
    public  ObservableCollection<LanguageInfo>? LanguageInfos { get; } = [
     new LanguageInfo(LangService.Instance.GetValue("Chinese"),"zh-CN"),
     new LanguageInfo(LangService.Instance.GetValue("English"),"en-US"),
    ];
}