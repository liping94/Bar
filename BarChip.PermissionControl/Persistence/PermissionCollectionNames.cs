using System.Text.RegularExpressions;
using BarChip.PermissionControl.Internal;

namespace BarChip.PermissionControl.Persistence;

/// <summary>
/// LiteDB 集合名称配置。宿主项目已有命名规范时可以全部替换。
/// </summary>
public sealed record PermissionCollectionNames
{
   private static readonly Regex ValidName = new(
      "^[A-Za-z0-9_]+$",
      RegexOptions.CultureInvariant | RegexOptions.Compiled);

   /// <summary>
   /// 模块集合。
   /// </summary>
   public string Modules { get; init; } = "permission_modules";

   /// <summary>
   /// 用户集合。
   /// </summary>
   public string Users { get; init; } = "permission_users";

   /// <summary>
   /// 角色集合。
   /// </summary>
   public string Roles { get; init; } = "permission_roles";

   /// <summary>
   /// 用户角色关系集合。
   /// </summary>
   public string UserRoles { get; init; } = "permission_user_roles";

   /// <summary>
   /// 用户和角色授权规则集合。
   /// </summary>
   public string PermissionRules { get; init; } = "permission_rules";

   /// <summary>
   /// 验证集合名符合 LiteDB 规则且彼此不重复。
   /// </summary>
   public void Validate()
   {
      var names = new[] { Modules, Users, Roles, UserRoles, PermissionRules };
      foreach (var name in names)
      {
         if (string.IsNullOrWhiteSpace(name) || !ValidName.IsMatch(name))
         {
            throw new ArgumentException(
               $"LiteDB collection name '{name}' may contain only letters, numbers, and underscores.");
         }
      }

      if (names.Distinct(PermissionKey.Comparer).Count() != names.Length)
         throw new ArgumentException("LiteDB permission collection names must be unique.");
   }
}
