using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Enums;
using BarChip.PermissionControl.Internal;
using BarChip.PermissionControl.Models;
using Prism.Mvvm;

namespace BarChip.PermissionControl.ViewModels;

/// <summary>
/// 模块树配置页的状态和操作。
/// </summary>
public partial class ModuleManagementViewModel : BindableBase
{
   private readonly IPermissionStore _store;
   private IReadOnlyList<ModuleDefinition> _allModules = Array.Empty<ModuleDefinition>();
   private ModuleTreeItemViewModel? _selectedNode;
   private string _moduleId = string.Empty;
   private string _code = string.Empty;
   private string _name = string.Empty;
   private ModuleType _type = ModuleType.Page;
   private string? _parentId;
   private string? _navigationTarget;
   private string? _iconKey;
   private string? _description;
   private int _sortOrder;
   private bool _isEnabled = true;
   private bool _isEditorEnabled;
   private string? _errorMessage;

   /// <summary>
   /// 创建模块管理 ViewModel 并从数据库加载模块树。
   /// </summary>
   /// <param name="store">持久化存储。</param>
   public ModuleManagementViewModel(IPermissionStore store)
   {
      _store = store ?? throw new ArgumentNullException(nameof(store));
      ReloadCore();
   }

   /// <summary>
   /// 模块树根节点。
   /// </summary>
   public ObservableCollection<ModuleTreeItemViewModel> Roots { get; } = new();

   /// <summary>
   /// 父模块下拉框候选项。
   /// </summary>
   public ObservableCollection<ModuleDefinition> ParentOptions { get; } = new();

   /// <summary>
   /// 当前树选中节点。
   /// </summary>
   public ModuleTreeItemViewModel? SelectedNode
   {
      get => _selectedNode;
      private set
      {
         if (!SetProperty(ref _selectedNode, value))
            return;

         RaisePropertyChanged(nameof(HasSelectedModule));
         NewChildCommand.NotifyCanExecuteChanged();
         DeleteSelectedModuleCommand.NotifyCanExecuteChanged();
      }
   }

   /// <summary>
   /// 当前是否选择了已经存在于模块树中的模块。
   /// </summary>
   public bool HasSelectedModule => SelectedNode is not null;

   /// <summary>
   /// 模块数据库 Id。
   /// </summary>
   public string ModuleId
   {
      get => _moduleId;
      private set => SetProperty(ref _moduleId, value);
   }

   /// <summary>
   /// 稳定业务编码。
   /// </summary>
   public string Code
   {
      get => _code;
      set => SetProperty(ref _code, value);
   }

   /// <summary>
   /// 显示名称。
   /// </summary>
   public string Name
   {
      get => _name;
      set => SetProperty(ref _name, value);
   }

   /// <summary>
   /// 模块类型。
   /// </summary>
   public ModuleType Type
   {
      get => _type;
      set => SetProperty(ref _type, value);
   }

   /// <summary>
   /// 父模块 Id；null 表示根模块。
   /// </summary>
   public string? ParentId
   {
      get => _parentId;
      set => SetProperty(ref _parentId, value);
   }

   /// <summary>
   /// 导航目标。
   /// </summary>
   public string? NavigationTarget
   {
      get => _navigationTarget;
      set => SetProperty(ref _navigationTarget, value);
   }

   /// <summary>
   /// 宿主资源图标键。
   /// </summary>
   public string? IconKey
   {
      get => _iconKey;
      set => SetProperty(ref _iconKey, value);
   }

   /// <summary>
   /// 用途说明。
   /// </summary>
   public string? Description
   {
      get => _description;
      set => SetProperty(ref _description, value);
   }

   /// <summary>
   /// 同级排序值。
   /// </summary>
   public int SortOrder
   {
      get => _sortOrder;
      set => SetProperty(ref _sortOrder, value);
   }

   /// <summary>
   /// 模块是否启用。
   /// </summary>
   public bool IsEnabled
   {
      get => _isEnabled;
      set => SetProperty(ref _isEnabled, value);
   }

   /// <summary>
   /// 右侧编辑表单是否可用。
   /// </summary>
   public bool IsEditorEnabled
   {
      get => _isEditorEnabled;
      private set
      {
         if (!SetProperty(ref _isEditorEnabled, value))
            return;

         SaveCommand.NotifyCanExecuteChanged();
         ClearParentCommand.NotifyCanExecuteChanged();
      }
   }

   /// <summary>
   /// 最后一次数据库操作错误；成功时为 null。
   /// </summary>
   public string? ErrorMessage
   {
      get => _errorMessage;
      private set => SetProperty(ref _errorMessage, value);
   }

   /// <summary>
   /// 响应 TreeView 选择变化并载入模块编辑表单。
   /// </summary>
   /// <param name="node">流程节点。</param>
   [RelayCommand]
   private void SelectModule(ModuleTreeItemViewModel? node)
   {
      SelectedNode = node;
      if (node is null)
         return;

      LoadEditor(node.Module);
   }

   /// <summary>
   /// 删除当前模块。调用前应由界面向管理员确认。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanDeleteSelectedModule))]
   private async Task DeleteSelectedModule()
   {
      if (SelectedNode is null)
         return;

      var selected = SelectedNode;
      if (!await PermissionConfirmation.ConfirmAsync(BarChip.Language.LangService.Instance.GetValue("UiDeleteThisModuleModulesWithChildrenCannotBeDeleted")))
         return;

      if (!Equals(selected, SelectedNode)) return;
      ExecuteDatabaseAction(() =>
      {
         _store.DeleteModule(SelectedNode.Module.Id);
         ReloadCore();
         ClearEditor();
      });
   }

   /// <summary>
   /// 判断选中的权限模块是否允许删除。
   /// </summary>
   /// <returns>选中的权限模块是否允许删除的判断结果。</returns>
   private bool CanDeleteSelectedModule() => SelectedNode is not null;

   /// <summary>
   /// 开始录入根目录模块。
   /// </summary>
   [RelayCommand]
   private void NewRoot() => StartNewModule(null, ModuleType.Directory);

   /// <summary>
   /// 在当前模块下开始录入子模块。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanCreateChild))]
   private void NewChild()
   {
      if (SelectedNode is null)
         return;

      StartNewModule(SelectedNode.Module.Id, ModuleType.Page);
   }

   /// <summary>
   /// 判断当前模块是否允许新建子模块。
   /// </summary>
   /// <returns>当前模块是否允许新建子模块的判断结果。</returns>
   private bool CanCreateChild() => SelectedNode is not null;

   /// <summary>
   /// 清空编辑区并开始创建权限模块。
   /// </summary>
   /// <param name="parentId">父级模块标识。</param>
   /// <param name="type">类型。</param>
   private void StartNewModule(string? parentId, ModuleType type)
   {
      SelectedNode = null;
      ModuleId = PermissionKey.NewId();
      Code = string.Empty;
      Name = string.Empty;
      Type = type;
      ParentId = parentId;
      NavigationTarget = null;
      IconKey = null;
      Description = null;
      SortOrder = 0;
      IsEnabled = true;
      IsEditorEnabled = true;
      ErrorMessage = null;
      RebuildParentOptions(ModuleId);
   }

   /// <summary>
   /// 保存当前模块编辑内容。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanSave))]
   private void Save()
   {
      var module = new ModuleDefinition(
         ModuleId,
         Code,
         Name,
         Type,
         ParentId,
         NavigationTarget,
         IconKey,
         Description,
         SortOrder,
         IsEnabled);

      ExecuteDatabaseAction(() =>
      {
         _store.UpsertModule(module);
         ReloadCore(module.Id);
      });
   }

   /// <summary>
   /// 判断当前编辑内容是否允许保存。
   /// </summary>
   /// <returns>当前编辑内容是否允许保存的判断结果。</returns>
   private bool CanSave() => IsEditorEnabled;

   /// <summary>
   /// 重新读取模块树。
   /// </summary>
   [RelayCommand]
   private void Reload() => ReloadCore(ModuleId);

   /// <summary>
   /// 把当前模块调整为根模块。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanClearParent))]
   private void ClearParent() => ParentId = null;

   /// <summary>
   /// 判断当前模块是否允许取消父级。
   /// </summary>
   /// <returns>当前模块是否允许取消父级的判断结果。</returns>
   private bool CanClearParent() => IsEditorEnabled;

   /// <summary>
   /// 重新加载当前权限管理页面的数据。
   /// </summary>
   /// <param name="selectedModuleId">当前选中的模块标识。</param>
   private void ReloadCore(string? selectedModuleId = null)
   {
      ErrorMessage = null;
      _allModules = _store.GetModules();
      var nodesById = _allModules.ToDictionary(
         module => module.Id,
         module => new ModuleTreeItemViewModel(module),
         PermissionKey.Comparer);

      Roots.Clear();
      foreach (var module in _allModules)
      {
         var node = nodesById[module.Id];
         if (!string.IsNullOrWhiteSpace(module.ParentId) &&
             nodesById.TryGetValue(module.ParentId, out var parent))
         {
            parent.Children.Add(node);
         }
         else
         {
            Roots.Add(node);
         }
      }

      SortTree(Roots);

      if (!string.IsNullOrWhiteSpace(selectedModuleId) &&
          nodesById.TryGetValue(selectedModuleId, out var selectedNode))
      {
         SelectModule(selectedNode);
      }
      else if (Roots.Count == 0)
      {
         ClearEditor();
      }
   }

   /// <summary>
   /// 加载编辑器。
   /// </summary>
   /// <param name="module">权限模块。</param>
   private void LoadEditor(ModuleDefinition module)
   {
      ModuleId = module.Id;
      Code = module.Code;
      Name = module.Name;
      Type = module.Type;
      ParentId = module.ParentId;
      NavigationTarget = module.NavigationTarget;
      IconKey = module.IconKey;
      Description = module.Description;
      SortOrder = module.SortOrder;
      IsEnabled = module.IsEnabled;
      IsEditorEnabled = true;
      ErrorMessage = null;
      RebuildParentOptions(module.Id);
   }

   /// <summary>
   /// 重新构建可选的父级模块。
   /// </summary>
   /// <param name="editedModuleId">正在编辑的模块标识。</param>
   private void RebuildParentOptions(string editedModuleId)
   {
      var excludedIds = GetDescendantIds(editedModuleId);
      excludedIds.Add(editedModuleId);

      ParentOptions.Clear();
      foreach (var module in _allModules.Where(module =>
                  module.Type != ModuleType.Action && !excludedIds.Contains(module.Id)))
      {
         ParentOptions.Add(module);
      }
   }

   /// <summary>
   /// 获取后代模块的标识集合。
   /// </summary>
   /// <param name="moduleId">权限模块标识。</param>
   /// <returns>指定模块的全部后代标识。</returns>
   private HashSet<string> GetDescendantIds(string moduleId)
   {
      var result = new HashSet<string>(PermissionKey.Comparer);
      var pending = new Queue<string>();
      pending.Enqueue(moduleId);

      while (pending.Count > 0)
      {
         var parentId = pending.Dequeue();
         foreach (var child in _allModules.Where(module =>
                     PermissionKey.Comparer.Equals(module.ParentId, parentId)))
         {
            if (result.Add(child.Id))
               pending.Enqueue(child.Id);
         }
      }

      return result;
   }

   /// <summary>
   /// 清除编辑器。
   /// </summary>
   private void ClearEditor()
   {
      SelectedNode = null;
      ModuleId = string.Empty;
      Code = string.Empty;
      Name = string.Empty;
      ParentId = null;
      NavigationTarget = null;
      IconKey = null;
      Description = null;
      SortOrder = 0;
      IsEnabled = true;
      ParentOptions.Clear();
      IsEditorEnabled = false;
   }

   /// <summary>
   /// 执行权限库操作并统一报告错误。
   /// </summary>
   /// <param name="action">流程动作。</param>
   private void ExecuteDatabaseAction(Action action)
   {
      try
      {
         ErrorMessage = null;
         action();
      }
      catch (Exception exception)
      {
         ErrorMessage = exception.Message;
      }
   }

   /// <summary>
   /// 按模块顺序排列树节点。
   /// </summary>
   /// <param name="nodes">流程节点集合。</param>
   private static void SortTree(ObservableCollection<ModuleTreeItemViewModel> nodes)
   {
      var sorted = nodes
         .OrderBy(node => node.Module.SortOrder)
         .ThenBy(node => node.Name, PermissionKey.Comparer)
         .ToArray();

      nodes.Clear();
      foreach (var node in sorted)
      {
         SortTree(node.Children);
         nodes.Add(node);
      }
   }
}
