using System.Collections.ObjectModel;
using BarChip.Language.Models;

namespace BarChip.Language;

public class LanguageConst
{
    private static readonly Lazy<LanguageConst> Lazy = new Lazy<LanguageConst>(() => new LanguageConst());
    public static LanguageConst Instance => Lazy.Value;
    
    public  ObservableCollection<LanguageInfo>? LanguageInfos { get; } = [
     new LanguageInfo(LangService.Instance.GetValue("Chinese"),"zh-CN"),
     new LanguageInfo(LangService.Instance.GetValue("English"),"en-US"),
    ];
}