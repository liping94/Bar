namespace BarChip.View.Models;

public class ConditionPageItem
{
   /// <summary>
   /// 标题
   /// </summary>
   public string? Title { get; set; }

   /// <summary>
   /// 可见性
   /// </summary>
   public bool Visible { get; set; } = true;

   /// <summary>
   /// 点击之后导航的视图名
   /// </summary>
   public string? NavigateView { get; set; }
}
