using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Enums;
using BarChip.PermissionControl.Internal;
using BarChip.PermissionControl.Models;

namespace BarChip.PermissionControl;

/// <summary>
/// 基于一份不可变数据快照执行权限计算。
/// </summary>
/// <remarks>
/// 本类型不访问数据库，因此一次判定没有 I/O，也不会持有锁。
/// 需要自动响应数据库配置变化时，请使用 <see cref="StoredPermissionService"/>。
/// </remarks>
public sealed class PermissionService : IPermissionService
{
   private readonly IReadOnlyList<ModuleDefinition> _modules;
   private readonly IReadOnlyDictionary<string, ModuleDefinition> _modulesById;
   private readonly IReadOnlyDictionary<string, ModuleDefinition> _modulesByCode;
   private readonly IReadOnlyDictionary<string, UserAccount> _usersById;
   private readonly IReadOnlyDictionary<string, RoleDefinition> _rolesById;
   private readonly IReadOnlyDictionary<string, IReadOnlyList<string>> _roleIdsByUserId;
   private readonly IReadOnlyDictionary<string, IReadOnlyList<PermissionRule>> _roleRules;

   /// <summary>
   /// 从已验证的数据快照创建权限计算器。
   /// </summary>
   public PermissionService(PermissionDataSet dataSet)
   {
      ArgumentNullException.ThrowIfNull(dataSet);

      // 预建索引，把频繁授权查询从遍历集合变为字典读取。
      _modules = dataSet.Modules;
      _modulesById = dataSet.Modules.ToDictionary(module => module.Id, PermissionKey.Comparer);
      _modulesByCode = dataSet.Modules.ToDictionary(module => module.Code, PermissionKey.Comparer);
      _usersById = dataSet.Users.ToDictionary(user => user.Id, PermissionKey.Comparer);
      _rolesById = dataSet.Roles.ToDictionary(role => role.Id, PermissionKey.Comparer);
      _roleIdsByUserId = BuildRoleAssignments(dataSet.UserRoles);
      _roleRules = BuildRuleIndex(dataSet.PermissionRules, PermissionSubjectType.Role);
   }

   /// <inheritdoc />
   public AuthorizationResult Authorize(string userId, string moduleCode)
   {
      EnsureKey(userId, nameof(userId));
      EnsureKey(moduleCode, nameof(moduleCode));

      if (!_usersById.TryGetValue(userId, out var user))
         return Denied(AuthorizationReason.UserNotFound, userId, moduleCode);

      if (!_modulesByCode.TryGetValue(moduleCode, out var module))
         return Denied(AuthorizationReason.ModuleNotFound, userId, moduleCode);

      if (user.IsEnabled == false)
         return Denied(AuthorizationReason.UserDisabled, userId, moduleCode, module);

      // 停用父目录等价于停用整棵子树，不能只检查目标节点自身。
      if (!IsModulePathEnabled(module))
         return Denied(AuthorizationReason.ModuleDisabled, userId, moduleCode, module);

      if (user.IsSuperAdministrator)
      {
         return new AuthorizationResult(
            true,
            AuthorizationReason.SuperAdministrator,
            userId,
            moduleCode,
            module,
            Array.Empty<PermissionRule>());
      }

      var matchedRules = FindMatchedRules(user.Id, module);

      // Deny 优先是安全边界：任何角色拒绝都不能被另一条 Allow 抵消。
      if (matchedRules.Any(rule => rule.Effect == PermissionEffect.Deny))
      {
         return new AuthorizationResult(
            false,
            AuthorizationReason.ExplicitlyDenied,
            userId,
            moduleCode,
            module,
            matchedRules);
      }

      if (matchedRules.Any(rule => rule.Effect == PermissionEffect.Allow))
      {
         return new AuthorizationResult(
            true,
            AuthorizationReason.AllowedByRule,
            userId,
            moduleCode,
            module,
            matchedRules);
      }

      return new AuthorizationResult(
         false,
         AuthorizationReason.NoAllowRule,
         userId,
         moduleCode,
         module,
         matchedRules);
   }

   /// <inheritdoc />
   public bool HasPermission(string userId, string moduleCode) =>
      Authorize(userId, moduleCode).IsAllowed;

   /// <inheritdoc />
   public IReadOnlyList<ModuleDefinition> GetAuthorizedModules(string userId)
   {
      EnsureKey(userId, nameof(userId));

      return _modules
         .Where(module => HasPermission(userId, module.Code))
         .OrderBy(module => module.SortOrder)
         .ThenBy(module => module.Name, PermissionKey.Comparer)
         .ThenBy(module => module.Id, PermissionKey.Comparer)
         .ToArray();
   }

   /// <inheritdoc />
   public IReadOnlyList<ModuleAccessNode> GetVisibleModuleTree(string userId)
   {
      EnsureKey(userId, nameof(userId));

      var authorizedIds = GetAuthorizedModules(userId)
         .Select(module => module.Id)
         .ToHashSet(PermissionKey.Comparer);
      var visibleIds = new HashSet<string>(authorizedIds, PermissionKey.Comparer);

      // 菜单若只返回授权叶子会断树，因此补入每个叶子的完整父链。
      foreach (var moduleId in authorizedIds)
         AddAncestors(moduleId, visibleIds);

      var visibleModules = _modules
         .Where(module => visibleIds.Contains(module.Id))
         .ToArray();
      var childrenByParentId = visibleModules
         .Where(module => !string.IsNullOrWhiteSpace(module.ParentId))
         .GroupBy(module => module.ParentId!, PermissionKey.Comparer)
         .ToDictionary(
            group => group.Key,
            group => (IReadOnlyList<ModuleDefinition>)SortModules(group).ToArray(),
            PermissionKey.Comparer);

      return SortModules(visibleModules.Where(module => string.IsNullOrWhiteSpace(module.ParentId)))
         .Select(module => BuildTreeNode(module, authorizedIds, childrenByParentId))
         .ToArray();
   }

   /// <inheritdoc />
   public void Dispose()
   {
   }

   private static AuthorizationResult Denied(
      AuthorizationReason reason,
      string userId,
      string moduleCode,
      ModuleDefinition? module = null) =>
      new(
         false,
         reason,
         userId,
         moduleCode,
         module,
         Array.Empty<PermissionRule>());

   private static void EnsureKey(string value, string parameterName)
   {
      if (string.IsNullOrWhiteSpace(value))
         throw new ArgumentException("Value cannot be null, empty, or whitespace.", parameterName);
   }

   private static IReadOnlyDictionary<string, IReadOnlyList<string>> BuildRoleAssignments(
      IEnumerable<UserRoleAssignment> assignments) =>
      assignments
         .GroupBy(assignment => assignment.UserId, PermissionKey.Comparer)
         .ToDictionary(
            group => group.Key,
            group => (IReadOnlyList<string>)group
               .Select(assignment => assignment.RoleId)
               .Distinct(PermissionKey.Comparer)
               .ToArray(),
            PermissionKey.Comparer);

   private static IReadOnlyDictionary<string, IReadOnlyList<PermissionRule>> BuildRuleIndex(
      IEnumerable<PermissionRule> rules,
      PermissionSubjectType subjectType) =>
      rules
         .Where(rule => rule.SubjectType == subjectType)
         .GroupBy(rule => rule.SubjectId, PermissionKey.Comparer)
         .ToDictionary(
            group => group.Key,
            group => (IReadOnlyList<PermissionRule>)group.ToArray(),
            PermissionKey.Comparer);

   private IReadOnlyList<PermissionRule> FindMatchedRules(
      string userId,
      ModuleDefinition module)
   {
      var candidates = new List<PermissionRule>();

      if (_roleIdsByUserId.TryGetValue(userId, out var roleIds))
      {
         foreach (var roleId in roleIds)
         {
            // 角色停用后，其 Allow 和 Deny 都完全退出权限计算。
            if (!_rolesById.TryGetValue(roleId, out var role) || !role.IsEnabled)
               continue;

            if (_roleRules.TryGetValue(roleId, out var roleRules))
               candidates.AddRange(roleRules);
         }
      }

      return candidates
         .Where(rule => RuleMatchesModule(rule, module))
         .ToArray();
   }

   private bool RuleMatchesModule(PermissionRule rule, ModuleDefinition module)
   {
      if (PermissionKey.Comparer.Equals(rule.ModuleId, module.Id))
         return true;

      if (!rule.AppliesToDescendants)
         return false;

      // 继承规则只沿目标节点父链匹配，不会错误地扩散到兄弟分支。
      var current = module;
      while (!string.IsNullOrWhiteSpace(current.ParentId) &&
             _modulesById.TryGetValue(current.ParentId, out current!))
      {
         if (PermissionKey.Comparer.Equals(rule.ModuleId, current.Id))
            return true;
      }

      return false;
   }

   private bool IsModulePathEnabled(ModuleDefinition module)
   {
      var current = module;
      while (true)
      {
         if (!current.IsEnabled)
            return false;

         if (string.IsNullOrWhiteSpace(current.ParentId) ||
             !_modulesById.TryGetValue(current.ParentId, out current!))
         {
            return true;
         }
      }
   }

   private void AddAncestors(string moduleId, ISet<string> visibleIds)
   {
      var current = _modulesById[moduleId];
      while (!string.IsNullOrWhiteSpace(current.ParentId) &&
             _modulesById.TryGetValue(current.ParentId, out current!))
      {
         visibleIds.Add(current.Id);
      }
   }

   private static ModuleAccessNode BuildTreeNode(
      ModuleDefinition module,
      ISet<string> authorizedIds,
      IReadOnlyDictionary<string, IReadOnlyList<ModuleDefinition>> childrenByParentId)
   {
      var children = childrenByParentId.TryGetValue(module.Id, out var childModules)
         ? childModules
            .Select(child => BuildTreeNode(child, authorizedIds, childrenByParentId))
            .ToArray()
         : Array.Empty<ModuleAccessNode>();

      return new ModuleAccessNode(module, authorizedIds.Contains(module.Id), children);
   }

   private static IOrderedEnumerable<ModuleDefinition> SortModules(
      IEnumerable<ModuleDefinition> modules) =>
      modules
         .OrderBy(module => module.SortOrder)
         .ThenBy(module => module.Name, PermissionKey.Comparer)
         .ThenBy(module => module.Id, PermissionKey.Comparer);
}
