using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Enums;
using BarChip.PermissionControl.Models;

namespace BarChip.PermissionControl;

/// <summary>
/// 供导航和权限编辑器共用的稳定业务权限编码。
/// </summary>
public static class ApplicationPermissions
{
   public const string Operation = "Test.Operation", Parameters = "Test.Parameters", Settings = "System.Settings",
      Calibration = "System.Calibration", Accounts = "Security.Permissions",
      Users = Accounts + ".Users", Roles = Accounts + ".Roles",
      StationParameters = Parameters + ".Station", CommonParameters = Parameters + ".Common",
      StationConfiguration = "Test.StationConfiguration";

   /// <summary>
   /// 页面。
   /// </summary>
   /// <param name="Code">权限模块编码。</param>
   /// <param name="Name">名称。</param>
   /// <param name="View">页面名称。</param>
   /// <param name="Available">是否可用。</param>
   public sealed record Page(string Code, string Name, string? View = null, bool Available = true);
   /// <summary>
   /// 分组。
   /// </summary>
   /// <param name="Code">权限模块编码。</param>
   /// <param name="Name">名称。</param>
   /// <param name="View">页面名称。</param>
   /// <param name="Pages">可导航页面集合。</param>
   public sealed record Group(string Code, string Name, string? View, IReadOnlyList<Page> Pages);
   /// <summary>
   /// 分组集合。
   /// </summary>
   public static IReadOnlyList<Group> Groups { get; } = new[]
   {
      new Group(Operation, "测试操作", "OperationView", new[] {
         new Page(Operation + ".Stations", "工位"), new Page(Operation + ".Chips", "Bar / Chip"),
         new Page(Operation + ".Comparison", "曲线对比"), new Page(Operation + ".Results", "测试记录"),
         new Page(Operation + ".Logs", "日志"), new Page(Operation + ".Magazine", "上料盒") }),
      new Group(Parameters, "测试参数", "TestSettingView", new[] {
         new Page(Parameters + ".Test", "测试条件", "TestConditionView"),
         new Page(Parameters + ".Metering", "计量点条件", "MeteringConditionView"),
         new Page(Parameters + ".Spectral", "光谱测试条件", "SpectralConditionView"),
         new Page(Parameters + ".Ea", "EA测试条件", "EaConditionView"),
         new Page(Parameters + ".Temperature", "温度条件", "TemperatureView"),
         new Page(Parameters + ".Qualification", "合格条件", "QualificationView"),
         new Page(Parameters + ".Classification", "参数分档规格", "ClassificationView"),
         new Page(Parameters + ".Curves", "曲线坐标", "CurvilinearView"),
         new Page(Parameters + ".Flow", "流程配置", "FlowConfigurationView"),
         new Page(Parameters + ".TemplateCsv", "模板配置", "CsvTemplateDesignerView") }),
      new Group(Settings, "系统配置", "SystemSettingView", new[] {
         new Page(Settings + ".Hardware", "硬件配置", "HardwareView"), new Page(Settings + ".Database", "数据配置", "DataBaseView"),
         new Page(Settings + ".Storage", "数据存储", Available:false), new Page(Settings + ".Factory", "工厂模式", Available:false) }),
      new Group(Calibration, "系统校准", "CalibrationView", new[] { new Page(Calibration, "系统校准", "CalibrationView") }),
      new Group(Accounts, "用户与角色", "PermissionManagementView", new[] { new Page(Users,"用户"), new Page(Roles,"角色") })
   };
   /// <summary>
   /// 可导航页面集合。
   /// </summary>
   public static IEnumerable<Page> Pages => Groups.SelectMany(g => g.Pages);
   /// <summary>
   /// 获取页面对应的权限编码。
   /// </summary>
   /// <param name="view">页面名称。</param>
   /// <returns>页面对应的权限编码；未登记页面时为 null。</returns>
   public static string? ForView(string view) => view switch
   {
      "ConditionBaseView" => StationParameters, "CommonParamView" => CommonParameters,
      "StationConfigurationView" => StationConfiguration,
      _ => Groups.FirstOrDefault(g => g.View == view)?.Code ?? Pages.FirstOrDefault(p => p.View == view)?.Code
   };
   /// <summary>
   /// 枚举权限目录中的叶子节点。
   /// </summary>
   /// <param name="code">权限模块编码。</param>
   /// <returns>权限目录中的页面定义集合。</returns>
   public static IEnumerable<Page> Leaves(string code) => code switch
   {
      // Navigation moved; existing station and flow grants retain their meaning.
      StationConfiguration => Leaves(StationParameters),
      StationParameters => Groups.First(g => g.Code == Parameters).Pages.Where(p => p.Code != Parameters + ".TemplateCsv"), CommonParameters => Groups.First(g => g.Code == Parameters).Pages.Where(p => p.Code == Parameters + ".TemplateCsv"),
      _ => Groups.FirstOrDefault(g => g.Code == code)?.Pages ?? Pages.Where(p => p.Code == code)
   };

   /// <summary>
   /// 登记业务权限目录，保留已有身份、停用状态及外部规则。
   /// </summary>
   /// <param name="store">持久化存储。</param>
   public static void Register(IPermissionStore store)
   {
      var existing = store.GetModules().ToDictionary(m => m.Code, StringComparer.OrdinalIgnoreCase);
      // 已删除的内置页面同时退出权限目录，避免角色编辑中留下无效入口。
      foreach (var suffix in new[] { ".Csv", ".Measurements" })
         if (existing.TryGetValue(Parameters + suffix, out var retired) && retired.Id == "builtin:" + Parameters + suffix)
         { store.DeleteModule(retired.Id); existing.Remove(retired.Code); }
      foreach (var group in Groups)
      {
         if (!existing.TryGetValue(group.Code, out var parent))
         {
            parent = new ModuleDefinition("builtin:" + group.Code, group.Code, group.Name, ModuleType.Page, NavigationTarget: group.View);
            store.UpsertModule(parent); existing.Add(parent.Code, parent);
         }
         var firstRegistration = group.Pages.Any(p => p.Code != group.Code) && !group.Pages.Any(p => p.Code != group.Code && existing.ContainsKey(p.Code));
         foreach (var page in group.Pages.Where(p => p.Code != group.Code))
         {
            if (existing.TryGetValue(page.Code, out var current))
            {
               if (current.Id == "builtin:" + page.Code && (current.Name != page.Name || current.SortOrder != Array.IndexOf(group.Pages.ToArray(), page)))
                  store.UpsertModule(current with { Name = page.Name, SortOrder = Array.IndexOf(group.Pages.ToArray(), page) });
               continue;
            }
            var module = new ModuleDefinition("builtin:" + page.Code, page.Code, page.Name, ModuleType.Page,
               parent.Id, page.View, SortOrder: Array.IndexOf(group.Pages.ToArray(), page), IsEnabled: page.Available);
            store.UpsertModule(module); existing.Add(module.Code, module);
         }
         // An old, exact page grant represented access to the entire old screen. Expand it once,
         // without making future pages inherit a newly introduced wildcard grant.
         if (firstRegistration)
            foreach (var role in store.GetRoles())
            {
               var rules = store.GetPermissionRules(PermissionSubjectType.Role, role.Id).ToList();
               var old = rules.FirstOrDefault(r => r.ModuleId == parent.Id && !r.AppliesToDescendants);
               if (old is null) continue;
               foreach (var page in group.Pages.Where(p => p.Available && p.Code != group.Code))
                  rules.Add(old with { ModuleId = existing[page.Code].Id });
               store.ReplaceRolePermissions(role.Id, rules);
            }
      }
   }
}
