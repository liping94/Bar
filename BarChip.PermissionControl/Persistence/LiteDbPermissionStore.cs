using System.IO;
using LiteDB;
using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Enums;
using BarChip.PermissionControl.Internal;
using BarChip.PermissionControl.Models;
using BarChip.PermissionControl.Persistence.Documents;

namespace BarChip.PermissionControl.Persistence;

/// <summary>
/// 使用单文件 LiteDB 持久化全部权限配置。
/// </summary>
public sealed class LiteDbPermissionStore : IPermissionStore
{
   private readonly object _syncRoot = new();
   private readonly LiteDatabase _database;
   private readonly ILiteCollection<ModuleDocument> _modules;
   private readonly ILiteCollection<UserDocument> _users;
   private readonly ILiteCollection<RoleDocument> _roles;
   private readonly ILiteCollection<UserRoleDocument> _userRoles;
   private readonly ILiteCollection<PermissionRuleDocument> _permissionRules;
   private bool _isDisposed;

   /// <summary>
   /// 打开数据库并创建所需集合索引。
   /// </summary>
   /// <param name="options">配置选项。</param>
   public LiteDbPermissionStore(LiteDbPermissionOptions options)
   {
      ArgumentNullException.ThrowIfNull(options);

      EnsureDatabaseDirectory(options.DatabasePath);
      _database = new LiteDatabase(options.CreateConnectionString());
      _modules = _database.GetCollection<ModuleDocument>(options.Collections.Modules);
      _users = _database.GetCollection<UserDocument>(options.Collections.Users);
      _roles = _database.GetCollection<RoleDocument>(options.Collections.Roles);
      _userRoles = _database.GetCollection<UserRoleDocument>(options.Collections.UserRoles);
      _permissionRules = _database.GetCollection<PermissionRuleDocument>(options.Collections.PermissionRules);

      EnsureIndexes();
   }

   /// <inheritdoc />
   public event EventHandler? DataChanged;

   /// <summary>
   /// 获取模块集合。
   /// </summary>
   /// <returns>权限模块定义集合。</returns>
   public IReadOnlyList<ModuleDefinition> GetModules()
   {
      lock (_syncRoot)
      {
         ThrowIfDisposed();
         return ReadModules();
      }
   }

   /// <summary>
   /// 获取用户集合。
   /// </summary>
   /// <returns>用户账号信息集合。</returns>
   public IReadOnlyList<UserAccount> GetUsers()
   {
      lock (_syncRoot)
      {
         ThrowIfDisposed();
         return ReadUsers();
      }
   }

   /// <summary>
   /// 获取角色集合。
   /// </summary>
   /// <returns>角色信息集合。</returns>
   public IReadOnlyList<RoleDefinition> GetRoles()
   {
      lock (_syncRoot)
      {
         ThrowIfDisposed();
         return ReadRoles();
      }
   }

   /// <summary>
   /// 读取指定用户关联的角色标识。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   /// <returns>指定用户已分配的角色标识集合。</returns>
   public IReadOnlyList<string> GetUserRoleIds(string userId)
   {
      EnsureKey(userId, nameof(userId));

      lock (_syncRoot)
      {
         ThrowIfDisposed();
         return _userRoles
            .Find(document => document.UserId == userId)
            .Select(document => document.RoleId)
            .Distinct(PermissionKey.Comparer)
            .ToArray();
      }
   }

   /// <summary>
   /// 获取权限规则集合。
   /// </summary>
   /// <param name="subjectType">权限主体类型。</param>
   /// <param name="subjectId">权限主体标识。</param>
   /// <returns>权限判定规则集合。</returns>
   public IReadOnlyList<PermissionRule> GetPermissionRules(
      PermissionSubjectType subjectType,
      string subjectId)
   {
      EnsureSubjectType(subjectType);
      EnsureKey(subjectId, nameof(subjectId));

      lock (_syncRoot)
      {
         ThrowIfDisposed();
         return _permissionRules
            .Find(document =>
               document.SubjectType == subjectType && document.SubjectId == subjectId)
            .Select(document => document.ToModel())
            .ToArray();
      }
   }

   /// <summary>
   /// 加载权限数据快照。
   /// </summary>
   /// <returns>权限库的完整数据快照。</returns>
   public PermissionDataSet LoadDataSet()
   {
      lock (_syncRoot)
      {
         ThrowIfDisposed();

         // 所有集合在同一临界区读取，避免配置保存期间拼出跨版本快照。
         return new PermissionDataSet(
            ReadModules(),
            ReadUsers(),
            ReadRoles(),
            _userRoles.FindAll().Select(document => document.ToModel()).ToArray(),
            _permissionRules.FindAll().Select(document => document.ToModel()).ToArray());
      }
   }

   /// <summary>
   /// 新增权限模块或更新已有模块。
   /// </summary>
   /// <param name="module">权限模块。</param>
   public void UpsertModule(ModuleDefinition module)
   {
      ArgumentNullException.ThrowIfNull(module);

      ExecuteWrite(() =>
      {
         ValidateModuleForWrite(module);
         _modules.Upsert(module.ToDocument());
      });
   }

   /// <summary>
   /// 删除权限模块。
   /// </summary>
   /// <param name="moduleId">权限模块标识。</param>
   public void DeleteModule(string moduleId)
   {
      EnsureKey(moduleId, nameof(moduleId));

      ExecuteWrite(() =>
      {
         if (_modules.FindById(moduleId) is null)
            throw new InvalidOperationException($"Module '{moduleId}' does not exist.");

         // 不做递归删除，避免管理员误删一个父节点时连带删除整棵权限树。
         if (_modules.FindAll().Any(module => PermissionKey.Comparer.Equals(module.ParentId, moduleId)))
            throw new InvalidOperationException("A module with children cannot be deleted.");

         _permissionRules.DeleteMany(rule => rule.ModuleId == moduleId);
         _modules.Delete(moduleId);
      });
   }

   /// <summary>
   /// 新增用户或更新已有用户。
   /// </summary>
   /// <param name="user">用户信息。</param>
   public void UpsertUser(UserAccount user)
   {
      ArgumentNullException.ThrowIfNull(user);

      ExecuteWrite(() =>
      {
         ValidateUserForWrite(user);
         _users.Upsert(user.ToDocument());
      });
   }

   /// <summary>
   /// 删除用户信息。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   public void DeleteUser(string userId)
   {
      EnsureKey(userId, nameof(userId));

      ExecuteWrite(() =>
      {
         if (_users.FindById(userId) is null)
            throw new InvalidOperationException($"User '{userId}' does not exist.");

         if (_users.FindById(userId)!.ToModel().IsSuperAdministrator)
            throw new InvalidOperationException(BarChip.Language.LangService.Instance.GetValue("UiSuperAdministratorsCannotBeDeleted"));

         _userRoles.DeleteMany(assignment => assignment.UserId == userId);
         _permissionRules.DeleteMany(rule =>
            rule.SubjectType == PermissionSubjectType.User && rule.SubjectId == userId);
         _users.Delete(userId);
      });
   }

   /// <summary>
   /// 新增角色或更新已有角色。
   /// </summary>
   /// <param name="role">角色信息。</param>
   public void UpsertRole(RoleDefinition role)
   {
      ArgumentNullException.ThrowIfNull(role);

      ExecuteWrite(() =>
      {
         ValidateRoleForWrite(role);
         _roles.Upsert(role.ToDocument());
      });
   }

   /// <summary>
   /// 删除角色信息。
   /// </summary>
   /// <param name="roleId">角色标识。</param>
   public void DeleteRole(string roleId)
   {
      EnsureKey(roleId, nameof(roleId));

      ExecuteWrite(() =>
      {
         if (_roles.FindById(roleId) is null)
            throw new InvalidOperationException($"Role '{roleId}' does not exist.");

         if (_userRoles.Exists(assignment => assignment.RoleId == roleId))
            throw new InvalidOperationException(BarChip.Language.LangService.Instance.GetValue("UiThisRoleIsInUseUpdateItsUserAssignments"));

         _userRoles.DeleteMany(assignment => assignment.RoleId == roleId);
         _permissionRules.DeleteMany(rule =>
            rule.SubjectType == PermissionSubjectType.Role && rule.SubjectId == roleId);
         _roles.Delete(roleId);
      });
   }

   /// <summary>
   /// 用新的角色集合替换用户原有角色关系。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   /// <param name="roleIds">角色信息标识集合。</param>
   public void ReplaceUserRoles(string userId, IEnumerable<string> roleIds)
   {
      EnsureKey(userId, nameof(userId));
      ArgumentNullException.ThrowIfNull(roleIds);

      var distinctRoleIds = roleIds
         .Where(roleId => !string.IsNullOrWhiteSpace(roleId))
         .Select(roleId => roleId.Trim())
         .Distinct(PermissionKey.Comparer)
         .ToArray();

      ExecuteWrite(() =>
      {
         EnsureUserExists(userId);
         EnsureRolesExist(distinctRoleIds);

         _userRoles.DeleteMany(assignment => assignment.UserId == userId);
         _permissionRules.DeleteMany(rule =>
            rule.SubjectType == PermissionSubjectType.User && rule.SubjectId == userId);

         if (distinctRoleIds.Length > 0)
         {
            _userRoles.InsertBulk(distinctRoleIds.Select(roleId =>
               new UserRoleAssignment(userId, roleId).ToDocument()));
         }
      });
   }

   /// <summary>
   /// 用新的权限规则替换角色原有授权。
   /// </summary>
   /// <param name="roleId">角色标识。</param>
   /// <param name="rules">配置规则。</param>
   public void ReplaceRolePermissions(string roleId, IEnumerable<PermissionRule> rules)
   {
      EnsureKey(roleId, nameof(roleId));
      ArgumentNullException.ThrowIfNull(rules);
      var materializedRules = rules.ToArray();

      ExecuteWrite(() =>
      {
         EnsureRoleExists(roleId);
         ValidateRules(PermissionSubjectType.Role, roleId, materializedRules);

         _permissionRules.DeleteMany(rule =>
            rule.SubjectType == PermissionSubjectType.Role && rule.SubjectId == roleId);

         if (materializedRules.Length > 0)
            _permissionRules.InsertBulk(materializedRules.Select(rule => rule.ToDocument()));
      });
   }

   /// <summary>
   /// 在同一事务中保存用户及其角色关系。
   /// </summary>
   /// <param name="user">用户信息。</param>
   /// <param name="roleIds">角色信息标识集合。</param>
   public void SaveUserWithRoles(UserAccount user, IEnumerable<string> roleIds)
   {
      ArgumentNullException.ThrowIfNull(user);
      ArgumentNullException.ThrowIfNull(roleIds);
      var ids = roleIds.Distinct(PermissionKey.Comparer).ToArray();
      ExecuteWrite(() =>
      {
         ValidateUserForWrite(user);
         EnsureRolesExist(ids);
         var previous = _users.FindById(user.Id)?.ToModel();
         if (previous?.IsSuperAdministrator == true && (!user.IsSuperAdministrator || user.IsEnabled == false))
            throw new InvalidOperationException(BarChip.Language.LangService.Instance.GetValue("UiSuperAdministratorsCannotBeDisabledOrDowngraded"));
         _users.Upsert(user.ToDocument());
         _userRoles.DeleteMany(a => a.UserId == user.Id);
         _permissionRules.DeleteMany(r => r.SubjectType == PermissionSubjectType.User && r.SubjectId == user.Id);
         if (ids.Length > 0) _userRoles.InsertBulk(ids.Select(id => new UserRoleAssignment(user.Id!, id).ToDocument()));
      });
   }

   /// <summary>
   /// 在同一事务中保存角色及其权限规则。
   /// </summary>
   /// <param name="role">角色信息。</param>
   /// <param name="rules">配置规则。</param>
   public void SaveRoleWithPermissions(RoleDefinition role, IEnumerable<PermissionRule> rules)
   {
      ArgumentNullException.ThrowIfNull(role);
      ArgumentNullException.ThrowIfNull(rules);
      var materialized = rules.ToArray();
      ExecuteWrite(() =>
      {
         ValidateRoleForWrite(role);
         _roles.Upsert(role.ToDocument());
         ValidateRules(PermissionSubjectType.Role, role.Id, materialized);
         _permissionRules.DeleteMany(r => r.SubjectType == PermissionSubjectType.Role && r.SubjectId == role.Id);
         if (materialized.Length > 0) _permissionRules.InsertBulk(materialized.Select(r => r.ToDocument()));
      });
   }

   /// <summary>
   /// 关闭数据库文件。
   /// </summary>
   public void Dispose()
   {
      lock (_syncRoot)
      {
         if (_isDisposed)
            return;

         _database.Dispose();
         _isDisposed = true;
      }
   }

   /// <summary>
   /// 确保数据库索引。
   /// </summary>
   private void EnsureIndexes()
   {
      // 唯一索引是数据库最后一道防线；应用层还会做不区分大小写的重复检查。
      _modules.EnsureIndex(module => module.Code, unique: true);
      _modules.EnsureIndex(module => module.ParentId);
      _users.EnsureIndex(user => user.UserName, unique: true);
      _roles.EnsureIndex(role => role.Name, unique: true);
      _userRoles.EnsureIndex(assignment => assignment.UserId);
      _userRoles.EnsureIndex(assignment => assignment.RoleId);
      _permissionRules.EnsureIndex(rule => rule.SubjectId);
      _permissionRules.EnsureIndex(rule => rule.ModuleId);
   }

   /// <summary>
   /// 读取模块集合。
   /// </summary>
   /// <returns>权限模块定义集合。</returns>
   private IReadOnlyList<ModuleDefinition> ReadModules() =>
      _modules.FindAll()
         .Select(document => document.ToModel())
         .OrderBy(module => module.SortOrder)
         .ThenBy(module => module.Name, PermissionKey.Comparer)
         .ToArray();

   /// <summary>
   /// 读取用户集合。
   /// </summary>
   /// <returns>用户账号信息集合。</returns>
   private IReadOnlyList<UserAccount> ReadUsers() =>
      _users.FindAll()
         .Select(document => document.ToModel())
         .OrderBy(user => user.DisplayName ?? user.UserName, PermissionKey.Comparer)
         .ToArray();

   /// <summary>
   /// 读取角色集合。
   /// </summary>
   /// <returns>角色信息集合。</returns>
   private IReadOnlyList<RoleDefinition> ReadRoles() =>
      _roles.FindAll()
         .Select(document => document.ToModel())
         .OrderBy(role => role.Name, PermissionKey.Comparer)
         .ToArray();

   /// <summary>
   /// 检查模块保存时的编码、父级和名称约束。
   /// </summary>
   /// <param name="module">权限模块。</param>
   private void ValidateModuleForWrite(ModuleDefinition module)
   {
      EnsureKey(module.Id, nameof(module.Id));
      EnsureKey(module.Code, nameof(module.Code));
      EnsureKey(module.Name, nameof(module.Name));

      if (!Enum.IsDefined(typeof(ModuleType), module.Type))
         throw new ArgumentOutOfRangeException(nameof(module.Type));

      var duplicateCode = _modules.FindAll().Any(existing =>
         !PermissionKey.Comparer.Equals(existing.Id, module.Id) &&
         PermissionKey.Comparer.Equals(existing.Code, module.Code));
      if (duplicateCode)
         throw new InvalidOperationException($"Module code '{module.Code}' already exists.");

      if (!string.IsNullOrWhiteSpace(module.ParentId))
      {
         if (PermissionKey.Comparer.Equals(module.Id, module.ParentId))
            throw new InvalidOperationException("A module cannot be its own parent.");

         var parent = _modules.FindById(module.ParentId);
         if (parent is null)
            throw new InvalidOperationException($"Parent module '{module.ParentId}' does not exist.");
         if (parent.Type == ModuleType.Action)
            throw new InvalidOperationException("An action module cannot contain child modules.");

         EnsureParentDoesNotCreateCycle(module.Id, parent);
      }

      if (module.Type == ModuleType.Action &&
          _modules.FindAll().Any(existing => PermissionKey.Comparer.Equals(existing.ParentId, module.Id)))
      {
         throw new InvalidOperationException("A module with children cannot be changed to Action type.");
      }
   }

   /// <summary>
   /// 检查模块父级修改是否会产生循环引用。
   /// </summary>
   /// <param name="moduleId">权限模块标识。</param>
   /// <param name="parent">父级对象。</param>
   private void EnsureParentDoesNotCreateCycle(string moduleId, ModuleDocument parent)
   {
      var current = parent;
      while (true)
      {
         if (PermissionKey.Comparer.Equals(current.Id, moduleId))
            throw new InvalidOperationException("The selected parent would create a module tree cycle.");

         if (string.IsNullOrWhiteSpace(current.ParentId))
            return;

         current = _modules.FindById(current.ParentId);
         if (current is null)
            throw new InvalidOperationException($"Parent module '{parent.ParentId}' does not exist.");
      }
   }

   /// <summary>
   /// 检查用户保存时的账号和凭据约束。
   /// </summary>
   /// <param name="user">用户信息。</param>
   private void ValidateUserForWrite(UserAccount user)
   {
      EnsureKey(user.Id, nameof(user.Id));
      EnsureKey(user.UserName, nameof(user.UserName));
      EnsureCredential(user);

      var duplicateName = _users.FindAll().Any(existing =>
         !PermissionKey.Comparer.Equals(existing.Id, user.Id) &&
         PermissionKey.Comparer.Equals(existing.UserName, user.UserName));
      if (duplicateName)
         throw new InvalidOperationException($"User name '{user.UserName}' already exists.");
   }

   /// <summary>
   /// 检查角色保存时的名称和唯一性约束。
   /// </summary>
   /// <param name="role">角色信息。</param>
   private void ValidateRoleForWrite(RoleDefinition role)
   {
      EnsureKey(role.Id, nameof(role.Id));
      EnsureKey(role.Name, nameof(role.Name));

      var duplicateName = _roles.FindAll().Any(existing =>
         !PermissionKey.Comparer.Equals(existing.Id, role.Id) &&
         PermissionKey.Comparer.Equals(existing.Name, role.Name));
      if (duplicateName)
         throw new InvalidOperationException($"Role name '{role.Name}' already exists.");
   }

   /// <summary>
   /// 验证配置规则。
   /// </summary>
   /// <param name="subjectType">权限主体类型。</param>
   /// <param name="subjectId">权限主体标识。</param>
   /// <param name="rules">配置规则。</param>
   private void ValidateRules(
      PermissionSubjectType subjectType,
      string subjectId,
      IReadOnlyList<PermissionRule> rules)
   {
      var moduleIds = new HashSet<string>(PermissionKey.Comparer);
      foreach (var rule in rules)
      {
         if (rule.SubjectType != subjectType ||
             !PermissionKey.Comparer.Equals(rule.SubjectId, subjectId))
         {
            throw new InvalidOperationException("Permission rule subject does not match the replaced subject.");
         }

         if (!Enum.IsDefined(typeof(PermissionEffect), rule.Effect))
            throw new ArgumentOutOfRangeException(nameof(rule.Effect));
         var module = _modules.FindById(rule.ModuleId);
         if (module is null)
            throw new InvalidOperationException($"Module '{rule.ModuleId}' does not exist.");
         if (module.Type == ModuleType.Action && rule.AppliesToDescendants)
            throw new InvalidOperationException("An action module permission cannot apply to descendants.");
         if (!moduleIds.Add(rule.ModuleId))
            throw new InvalidOperationException($"Module '{rule.ModuleId}' has more than one direct rule.");
      }
   }

   /// <summary>
   /// 检查指定用户是否存在。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   private void EnsureUserExists(string userId)
   {
      if (_users.FindById(userId) is null)
         throw new InvalidOperationException($"User '{userId}' does not exist.");
   }

   /// <summary>
   /// 检查指定角色是否存在。
   /// </summary>
   /// <param name="roleId">角色标识。</param>
   private void EnsureRoleExists(string roleId)
   {
      if (_roles.FindById(roleId) is null)
         throw new InvalidOperationException($"Role '{roleId}' does not exist.");
   }

   /// <summary>
   /// 检查所有待分配角色是否存在。
   /// </summary>
   /// <param name="roleIds">角色信息标识集合。</param>
   private void EnsureRolesExist(IEnumerable<string> roleIds)
   {
      foreach (var roleId in roleIds)
         EnsureRoleExists(roleId);
   }

   /// <summary>
   /// 在事务中执行权限数据写入。
   /// </summary>
   /// <param name="action">流程动作。</param>
   private void ExecuteWrite(Action action)
   {
      lock (_syncRoot)
      {
         ThrowIfDisposed();
         _database.BeginTrans();

         try
         {
            action();
            _database.Commit();
         }
         catch
         {
            _database.Rollback();
            throw;
         }
      }

      // 事件必须在锁外触发，订阅者才能安全地重新读取数据库。
      DataChanged?.Invoke(this, EventArgs.Empty);
   }

   /// <summary>
   /// 确保数据库文件目录。
   /// </summary>
   /// <param name="databasePath">数据库文件路径。</param>
   private static void EnsureDatabaseDirectory(string databasePath)
   {
      if (databasePath.StartsWith(':') && databasePath.EndsWith(':'))
         return;

      var directory = Path.GetDirectoryName(databasePath);
      if (!string.IsNullOrWhiteSpace(directory))
         Directory.CreateDirectory(directory);
   }

   /// <summary>
   /// 确保权限主体类型。
   /// </summary>
   /// <param name="subjectType">权限主体类型。</param>
   private static void EnsureSubjectType(PermissionSubjectType subjectType)
   {
      if (!Enum.IsDefined(typeof(PermissionSubjectType), subjectType))
         throw new ArgumentOutOfRangeException(nameof(subjectType));
   }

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
   /// 确保密码凭据。
   /// </summary>
   /// <param name="user">用户信息。</param>
   private static void EnsureCredential(UserAccount user)
   {
      if (user.Credential is null ||
          string.IsNullOrWhiteSpace(user.Credential.Hash) ||
          string.IsNullOrWhiteSpace(user.Credential.Salt))
      {
         throw new InvalidOperationException("A user password is required.");
      }
   }

   /// <summary>
   /// 检查实例是否已释放。
   /// </summary>
   private void ThrowIfDisposed()
   {
      if (_isDisposed)
         throw new ObjectDisposedException(nameof(LiteDbPermissionStore));
   }
}
