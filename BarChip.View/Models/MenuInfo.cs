using Newtonsoft.Json;

namespace BarChip.View.Models;

public class MenuInfo
{
   /// <summary>
   /// 权限模块编码。
   /// </summary>
   [JsonProperty("code")]
   public string? Code { get; set; }
   /// <summary>
   /// 标题
   /// </summary>
   [JsonProperty("title")]
   public string? Title { get; set; }

   /// <summary>
   /// 图片
   /// </summary>
   [JsonProperty("image")]
   public string? Image { get; set; }

   /// <summary>
   /// 选中图片
   /// </summary>
   [JsonProperty("checkImage")]
   public string? CheckImage { get; set; }

   /// <summary>
   /// 可见性
   /// </summary>
   [JsonIgnore]
   public bool Visible { get; set; } = true;

   /// <summary>
   /// 导航视图名
   /// </summary>
   [JsonProperty("viewName")]
   public string? ViewName { get; set; }

}