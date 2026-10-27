using BarChip.PermissionControl.Enums;
using BarChip.PermissionControl.Internal;
using BarChip.PermissionControl.Models;

namespace BarChip.PermissionControl;

/// <summary>
/// 权限计算使用的一致性只读快照。
/// </summary>
public sealed class PermissionDataSet
{
   /// <summary>
   /// 创建并验证一份权限数据快照。
   /// </summary>
   /// <param name="modules">模块集合。</param>
   /// <param name="users">用户集合。</param>
   /// <param name="roles">角色集合。</param>
   /// <param name="userRoles">用户角色关系集合。</param>
   /// <param name="permissionRules">权限规则集合。</param>
   public PermissionDataSet(
      IEnumerable<ModuleDefinition> modules,
      IEnumerable<UserAccount> users,
      IEnumerable<RoleDefinition>? roles = null,
      IEnumerable<UserRoleAssignment>? userRoles = null,
      IEnumerable<PermissionRule>? permissionRules = null)
   {
      ArgumentNullException.ThrowIfNull(modules);
      ArgumentNullException.ThrowIfNull(users);

      // 立即复制调用方集合。后续数据库或 UI 修改不会改变当前判定快照。
      Modules = Array.AsReadOnly(modules.ToArray());
      Users = Array.AsReadOnly(users.ToArray());
      Roles = Array.AsReadOnly((roles ?? Array.Empty<RoleDefinition>()).ToArray());
      UserRoles = Array.AsReadOnly((userRoles ?? Array.Empty<UserRoleAssignment>()).ToArray());
      PermissionRules = Array.AsReadOnly((permissionRules ?? Array.Empty<PermissionRule>()).ToArray());

      Validate();
   }

   /// <summary>
   /// 全部模块。
   /// </summary>
   public IReadOnlyList<ModuleDefinition> Modules { get; }

   /// <summary>
   /// 全部用户。
   /// </summary>
   public IReadOnlyList<UserAccount> Users { get; }

   /// <summary>
   /// 全部角色。
   /// </summary>
   public IReadOnlyList<RoleDefinition> Roles { get; }

   /// <summary>
   /// 全部用户角色关系。
   /// </summary>
   public IReadOnlyList<UserRoleAssignment> UserRoles { get; }

   /// <summary>
   /// 全部用户和角色授权规则。
   /// </summary>
   public IReadOnlyList<PermissionRule> PermissionRules { get; }

   /// <summary>
   /// 检查配置的内容和引用是否有效。
   /// </summary>
   private void Validate()
   {
      // 一次收集全部错误，维护人员不必逐个修复、逐次重启。
      var errors = new List<string>();

      ValidateModules(errors);
      ValidateUsersAndRoles(errors);
      ValidateRelationships(errors);

      if (errors.Count > 0)
         throw new PermissionDataValidationException(errors.AsReadOnly());
   }

   /// <summary>
   /// 验证模块集合。
   /// </summary>
   /// <param name="errors">校验错误集合。</param>
   private void ValidateModules(List<string> errors)
   {
      ValidateRequiredAndUnique(Modules, module => module.Id, "Module.Id", errors);
      ValidateRequiredAndUnique(Modules, module => module.Code, "Module.Code", errors);

      foreach (var module in Modules)
      {
         if (string.IsNullOrWhiteSpace(module.Name))
            errors.Add($"Module '{module.Id}' has an empty Name.");

         if (!Enum.IsDefined(typeof(ModuleType), module.Type))
            errors.Add($"Module '{module.Id}' has invalid Type '{module.Type}'.");
      }

      var modulesById = Modules
         .Where(module => !string.IsNullOrWhiteSpace(module.Id))
         .GroupBy(module => module.Id, PermissionKey.Comparer)
         .ToDictionary(group => group.Key, group => group.First(), PermissionKey.Comparer);

      foreach (var module in Modules)
      {
         if (string.IsNullOrWhiteSpace(module.ParentId))
            continue;

         if (!modulesById.ContainsKey(module.ParentId))
            errors.Add($"Module '{module.Id}' references missing parent '{module.ParentId}'.");
      }

      ValidateModuleCycles(modulesById, errors);
   }

   /// <summary>
   /// 验证用户和角色配置。
   /// </summary>
   /// <param name="errors">校验错误集合。</param>
   private void ValidateUsersAndRoles(List<string> errors)
   {
      ValidateRequiredAndUnique(Users, user => user.Id, "User.Id", errors);
      ValidateRequiredAndUnique(Users, user => user.UserName, "User.UserName", errors);
      ValidateRequiredAndUnique(Roles, role => role.Id, "Role.Id", errors);
      ValidateRequiredAndUnique(Roles, role => role.Name, "Role.Name", errors);
   }

   /// <summary>
   /// 验证用户、角色和权限之间的引用关系。
   /// </summary>
   /// <param name="errors">校验错误集合。</param>
   private void ValidateRelationships(List<string> errors)
   {
      var moduleIds = Modules.Select(module => module.Id).ToHashSet(PermissionKey.Comparer);
      var userIds = Users.Select(user => user.Id).ToHashSet(PermissionKey.Comparer);
      var roleIds = Roles.Select(role => role.Id).ToHashSet(PermissionKey.Comparer);

      foreach (var assignment in UserRoles)
      {
         if (!userIds.Contains(assignment.UserId))
            errors.Add($"User-role assignment references missing user '{assignment.UserId}'.");
         if (!roleIds.Contains(assignment.RoleId))
            errors.Add($"User-role assignment references missing role '{assignment.RoleId}'.");
      }

      foreach (var rule in PermissionRules)
      {
         if (!moduleIds.Contains(rule.ModuleId))
            errors.Add($"Permission rule references missing module '{rule.ModuleId}'.");

         var subjectExists = rule.SubjectType switch
         {
            PermissionSubjectType.User => userIds.Contains(rule.SubjectId),
            PermissionSubjectType.Role => roleIds.Contains(rule.SubjectId),
            _ => false
         };

         if (!subjectExists)
            errors.Add($"Permission rule references missing {rule.SubjectType} '{rule.SubjectId}'.");

         if (!Enum.IsDefined(typeof(PermissionSubjectType), rule.SubjectType))
            errors.Add($"Permission rule has invalid subject type '{rule.SubjectType}'.");
         if (!Enum.IsDefined(typeof(PermissionEffect), rule.Effect))
            errors.Add($"Permission rule for '{rule.SubjectId}' has invalid effect '{rule.Effect}'.");
      }
   }

   /// <summary>
   /// 检查必填字段和标识唯一性。
   /// </summary>
   /// <param name="items">条目集合。</param>
   /// <param name="keySelector">从对象取得稳定键的函数。</param>
   /// <param name="fieldName">字段名称。</param>
   /// <param name="errors">校验错误集合。</param>
   private static void ValidateRequiredAndUnique<T>(
      IEnumerable<T> items,
      Func<T, string> keySelector,
      string fieldName,
      List<string> errors)
   {
      var keys = new HashSet<string>(PermissionKey.Comparer);

      foreach (var item in items)
      {
         var key = keySelector(item);
         if (string.IsNullOrWhiteSpace(key))
         {
            errors.Add($"{fieldName} cannot be empty.");
            continue;
         }

         if (!keys.Add(key))
            errors.Add($"Duplicate {fieldName} '{key}'.");
      }
   }

   /// <summary>
   /// 验证模块之间的循环引用。
   /// </summary>
   /// <param name="modulesById">按标识建立的模块索引。</param>
   /// <param name="errors">校验错误集合。</param>
   private static void ValidateModuleCycles(
      IReadOnlyDictionary<string, ModuleDefinition> modulesById,
      List<string> errors)
   {
      var reportedCycles = new HashSet<string>(PermissionKey.Comparer);

      foreach (var module in modulesById.Values)
      {
         var path = new HashSet<string>(PermissionKey.Comparer);
         var current = module;

         // 沿父链向上走；在同一路径第二次遇到同一 Id 就说明存在环。
         while (true)
         {
            if (!path.Add(current.Id))
            {
               if (reportedCycles.Add(current.Id))
                  errors.Add($"Module tree contains a cycle involving '{current.Id}'.");
               break;
            }

            if (string.IsNullOrWhiteSpace(current.ParentId) ||
                !modulesById.TryGetValue(current.ParentId, out current!))
            {
               break;
            }
         }
      }
   }
}
