namespace BarChip.View.Models;

public class UserInfo
{
   /// <summary>
   /// 编号
   /// </summary>
   public int Index { get; set; }

   /// <summary>
   /// 用户名
   /// </summary>
   public string? Name { get; set; }

   /// <summary>
   /// 角色
   /// </summary>
   public string? Role { get; set; }

   /// <summary>
   /// 所属企业
   /// </summary>
   public string? Enterprise { get; set; }
   /// <summary>
   /// 联系电话
   /// </summary>
   public string? PhoneNumber { get; set; }
   /// <summary>
   /// 注册时间
   /// </summary>
   public DateTime? RegisterTime { get; set; }
}