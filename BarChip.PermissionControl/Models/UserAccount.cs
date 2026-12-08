namespace BarChip.PermissionControl.Models;

public class UserAccount
{
   /// <summary>
   /// 用户主键，应与登录系统返回的用户 Id 保持一致
   /// </summary>
   public string? Id { get; set; }
   /// <summary>
   /// 唯一登录名
   /// </summary>
   public string? UserName { get; set; }
   /// <summary>
   /// 配置界面显示名称；为空时显示登录名
   /// </summary>
   public string? DisplayName { get; set; }

   /// <summary>
   /// 停用用户不能访问任何模块
   /// </summary>
   public bool? IsEnabled { get; set; } = true;
   /// <summary>
   /// 是否绕过普通规则访问所有启用模块
   /// </summary>
   public bool IsSuperAdministrator { get; set; }

   /// <summary>
   /// 用户密码哈希和盐；不保存明文密码
   /// </summary>
   public PasswordCredential? Credential { get; set; }

   /// <summary>
   /// 配置界面使用的名称；未配置显示名称时回退到登录名。
   /// </summary>
   public string EffectiveDisplayName =>
      string.IsNullOrWhiteSpace(DisplayName) ? UserName : DisplayName;

   /// <summary>
   /// 是否已设置密码凭据。
   /// </summary>
   public bool HasPassword => Credential is not null;

   /// <summary>创建当前账号记录的独立副本。</summary>
   public UserAccount Clone() => new()
   {
      Id = Id,
      UserName = UserName,
      DisplayName = DisplayName,
      IsEnabled = IsEnabled,
      IsSuperAdministrator = IsSuperAdministrator,
      Credential = Credential
   };
}
