using BarChip.PermissionControl.Models;

namespace BarChip.View.Models.Accounts;

/// <summary>
/// 账号选择项及其角色说明。
/// </summary>
/// <param name="User">用户信息。</param>
/// <param name="RoleText">角色信息文本。</param>
public sealed record AccountOption(UserAccount User, string RoleText)
{
    /// <summary>
    /// 显示标签。
    /// </summary>
    public string Label => $"{User.EffectiveDisplayName}（{User.UserName}）";
}
