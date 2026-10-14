namespace BarChip.PermissionControl.Enums;

/// <summary>
/// 模块在功能树中的用途。
/// </summary>
public enum ModuleType
{
   /// <summary>
   /// 只负责组织子节点，本身通常没有导航目标。
   /// </summary>
   Directory = 1,

   /// <summary>
   /// 可以导航到 WPF 页面或视图的功能节点。
   /// </summary>
   Page = 2,

   /// <summary>
   /// 页面内的按钮、命令或其他细粒度业务操作。
   /// </summary>
   Action = 3
}
