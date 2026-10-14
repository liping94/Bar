using Newtonsoft.Json;
using System.IO;
using System.Reflection;

namespace BarChip.View.Utils;

public class ResourceLoader
{
   /// <summary>
   /// 从程序集中获取资源
   /// </summary>
   /// <typeparam name="T"></typeparam>
   /// <param name="path">path 的格式通常是 [项目默认命名空间.文件夹名.文件名.json]</param>
   /// <returns></returns>
   public static T? LoadJsonFromResource<T>(string path)
   {
      var assembly = Assembly.GetExecutingAssembly();
      using var stream = assembly.GetManifestResourceStream(path);
      if (null == stream)
         return default;
      using var reader = new StreamReader(stream);
      var content = reader.ReadToEnd();
      if (typeof(T) == typeof(string))
         return (T)(object)content;
      return JsonConvert.DeserializeObject<T>(content);
   }

   /// <summary>
   /// 从程序集中获取资源
   /// </summary>
   /// <typeparam name="T"></typeparam>
   /// <param name="path">path 的格式通常是 [项目默认命名空间.文件夹名.文件名.json]</param>
   /// <returns></returns>
   public static async Task<T?> LoadJsonFromResourceAsync<T>(string path)
   {
      var assembly = Assembly.GetExecutingAssembly();
      await using var stream = assembly.GetManifestResourceStream(path);
      if(null == stream)
         return default;
      using var reader = new StreamReader(stream);
      var content = await reader.ReadToEndAsync();
      if (typeof(T) == typeof(string))
         return (T)(object)content;
      var result = JsonConvert.DeserializeObject<T>(content);
      return result ?? default;
   }
}