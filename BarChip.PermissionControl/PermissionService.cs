using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Enums;
using BarChip.PermissionControl.Internal;
using BarChip.PermissionControl.Models;

namespace BarChip.PermissionControl;

/// <summary>
/// 基于一份不可变数据快照执行权限计算。
/// </summary>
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
   /// <param name="dataSet">权限数据快照。</param>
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

   /// <summary>
   /// 根据用户、角色及继承规则判定指定模块的访问权限。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   /// <param name="moduleCode">权限模块编码。</param>
   /// <returns>包含允许状态和原因的权限判定结果。</returns>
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

   /// <summary>
   /// 判断是否具有权限。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   /// <param name="moduleCode">权限模块编码。</param>
   /// <returns>具有权限的判断结果。</returns>
   public bool HasPermission(string userId, string moduleCode) =>
      Authorize(userId, moduleCode).IsAllowed;

   /// <summary>
   /// 取得指定用户实际允许访问的模块集合。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   /// <returns>权限模块定义集合。</returns>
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

   /// <summary>
   /// 构造指定用户可见的模块树并补齐必要的祖先节点。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   /// <returns>包含可访问节点及必要祖先的模块树。</returns>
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

   /// <summary>
   /// 完成释放接口调用；当前内存权限服务没有需要释放的资源。
   /// </summary>
   public void Dispose()
   {
   }

   /// <summary>
   /// 创建拒绝访问的权限判定结果。
   /// </summary>
   /// <param name="reason">权限判定原因。</param>
   /// <param name="userId">用户标识。</param>
   /// <param name="moduleCode">权限模块编码。</param>
   /// <param name="module">权限模块。</param>
   /// <returns>包含允许状态和原因的权限判定结果。</returns>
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

   /// <summary>
   /// 检查标识或编码是否为空。
   /// </summary>
   /// <param name="value">待处理的值。</param>
   /// <param name="parameterName">转换或调用参数名称。</param>
   private static void EnsureKey(string value, string parameterName)
   {
      if (string.IsNullOrWhiteSpace(value))
         throw new ArgumentException("Value cannot be null, empty, or whitespace.", parameterName);
   }

   /// <summary>
   /// 构建用户角色分配。
   /// </summary>
   /// <param name="assignments">用户角色关系集合。</param>
   /// <returns>按用户标识组织的角色分配索引。</returns>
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

   /// <summary>
   /// 构建权限规则索引。
   /// </summary>
   /// <param name="rules">配置规则。</param>
   /// <param name="subjectType">权限主体类型。</param>
   /// <returns>按权限主体组织的规则索引。</returns>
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

   /// <summary>
   /// 查找当前用户及角色对目标模块适用的规则。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   /// <param name="module">权限模块。</param>
   /// <returns>权限判定规则集合。</returns>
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

   /// <summary>
   /// 判断权限规则是否适用于目标模块。
   /// </summary>
   /// <param name="rule">规则。</param>
   /// <param name="module">权限模块。</param>
   /// <returns>权限规则是否适用于目标模块。</returns>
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

   /// <summary>
   /// 检查模块及其祖先是否均已启用。
   /// </summary>
   /// <param name="module">权限模块。</param>
   /// <returns>检查模块及其祖先是否均已启用的判断结果。</returns>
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

   /// <summary>
   /// 将模块的祖先节点加入结果集合。
   /// </summary>
   /// <param name="moduleId">权限模块标识。</param>
   /// <param name="visibleIds">是否可见标识集合。</param>
   private void AddAncestors(string moduleId, ISet<string> visibleIds)
   {
      var current = _modulesById[moduleId];
      while (!string.IsNullOrWhiteSpace(current.ParentId) &&
             _modulesById.TryGetValue(current.ParentId, out current!))
      {
         visibleIds.Add(current.Id);
      }
   }

   /// <summary>
   /// 构建树节点。
   /// </summary>
   /// <param name="module">权限模块。</param>
   /// <param name="authorizedIds">允许访问的模块标识集合。</param>
   /// <param name="childrenByParentId">按父级标识分组的子模块。</param>
   /// <returns>包含实际权限的模块树节点。</returns>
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

   /// <summary>
   /// 按配置顺序排列权限模块。
   /// </summary>
   /// <param name="modules">模块集合。</param>
   /// <returns>按模块配置顺序排列的模块集合。</returns>
   private static IOrderedEnumerable<ModuleDefinition> SortModules(
      IEnumerable<ModuleDefinition> modules) =>
      modules
         .OrderBy(module => module.SortOrder)
         .ThenBy(module => module.Name, PermissionKey.Comparer)
         .ThenBy(module => module.Id, PermissionKey.Comparer);
}
