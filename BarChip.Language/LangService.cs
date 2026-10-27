using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Windows;

namespace BarChip.Language;

public class LangService
{
   private static readonly Lazy<LangService> Lazy = new(() => new LangService());
   /// <summary>
   /// 共享实例。
   /// </summary>
   public static LangService Instance => Lazy.Value;

   /// <summary>
   /// 根据系统自动加载语言
   /// </summary>
   public void AutoSetLanguage()
   {
      var langCode = CultureInfo.CurrentUICulture.Name;
    //  langCode = "en-US";
      //var supportedLanguages = GetAvailableLanguages().ToList();
      //var target = supportedLanguages.FirstOrDefault(p => p?.Equals(langCode) == true) ??
      //             supportedLanguages.FirstOrDefault(p => langCode.StartsWith(p.Split('-')[0])) ??
      //             supportedLanguages.FirstOrDefault();
      //if (!string.IsNullOrEmpty(target))
      SwitchLang(langCode);
   }


   /// <summary>
   /// 获取可选界面语言。
   /// </summary>
   /// <param name="preFix">生成字段名使用的前缀。</param>
   /// <returns>从语言资源中发现的可用语言名称。</returns>
   public static IEnumerable<string?> GetAvailableLanguages(string preFix = "Languages/")
   {
      var assembly = Assembly.GetExecutingAssembly();
      //WPF资源段的固定名称格式：程序集名.g.resources
      var sourceName = $"{assembly.GetName().Name}.g.resources";
      using var stream = assembly.GetManifestResourceStream(sourceName);
      if (null == stream)
         yield return null;
      using var reader = new ResourceReader(stream!);
      foreach (DictionaryEntry entry in reader)
      {
         var path = entry.Key.ToString();
         if (path?.StartsWith(preFix, StringComparison.OrdinalIgnoreCase) == true && path.EndsWith(".baml"))
         {
            var code = path.Replace(preFix, "").Replace(".baml", "");
            yield return code;
         }
      }
   }

   /// <summary>
   /// 根据语言code切换语言
   /// </summary>
   /// <param name="langCode">语言code</param>
   public void SwitchLang(string langCode)
   {
      var uri = $"/BarChip.Language;component/Languages/{langCode}.xaml";
      var dictionary = new ResourceDictionary { Source = new Uri(uri, UriKind.RelativeOrAbsolute) };
      //找到资源中的旧语言并移除
      var lang = Application.Current.Resources.MergedDictionaries?.FirstOrDefault(p =>
         p.Source != null && p.Source.OriginalString.Contains("Languages/"));
      if (null != lang)
         Application.Current.Resources.MergedDictionaries?.Remove(lang);
      Application.Current.Resources.MergedDictionaries?.Add(dictionary);
   }

   /// <summary>
   /// 根据key获取资源
   /// </summary>
   /// <param name="key">资源key值</param>
   /// <returns>根据key获取资源。</returns>
   public string GetValue(string key)
   {
      if (Application.Current.TryFindResource(key) is string data)
         return data;
      return "";
   }
}
