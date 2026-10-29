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
      new Group(Operation, BarChip.Language.LangService.Instance.GetValue("HpOperation"), "OperationView", new[] {
         new Page(Operation + ".Stations", BarChip.Language.LangService.Instance.GetValue("CsvTemplateStation")), new Page(Operation + ".Chips", "Bar / Chip"),
         new Page(Operation + ".Comparison", BarChip.Language.LangService.Instance.GetValue("UiChartComparison")), new Page(Operation + ".Results", BarChip.Language.LangService.Instance.GetValue("UiTestRecords")),
         new Page(Operation + ".Logs", BarChip.Language.LangService.Instance.GetValue("UiLog")), new Page(Operation + ".Magazine", BarChip.Language.LangService.Instance.GetValue("UiMagazine")) }),
      new Group(Parameters, BarChip.Language.LangService.Instance.GetValue("HpParams"), "TestSettingView", new[] {
         new Page(Parameters + ".Test", BarChip.Language.LangService.Instance.GetValue("TsvMenuTest"), "TestConditionView"),
         new Page(Parameters + ".Metering", BarChip.Language.LangService.Instance.GetValue("TsvMenuMetering"), "MeteringConditionView"),
         new Page(Parameters + ".Spectral", BarChip.Language.LangService.Instance.GetValue("TsvMenuSpectral"), "SpectralConditionView"),
         new Page(Parameters + ".Ea", BarChip.Language.LangService.Instance.GetValue("TsvMenuEa"), "EaConditionView"),
         new Page(Parameters + ".Temperature", BarChip.Language.LangService.Instance.GetValue("TsvMenuTemperature"), "TemperatureView"),
         new Page(Parameters + ".Qualification", BarChip.Language.LangService.Instance.GetValue("TsvMenuQualification"), "QualificationView"),
         new Page(Parameters + ".Classification", BarChip.Language.LangService.Instance.GetValue("TsvMenuClassification"), "ClassificationView"),
         new Page(Parameters + ".Curves", BarChip.Language.LangService.Instance.GetValue("TsvMenuCurvilinear"), "CurvilinearView"),
         new Page(Parameters + ".Flow", BarChip.Language.LangService.Instance.GetValue("TsvMenuFlow"), "FlowConfigurationView"),
         new Page(Parameters + ".TemplateCsv", BarChip.Language.LangService.Instance.GetValue("CsvTemplateTitle"), "CsvTemplateDesignerView") }),
      new Group(Settings, BarChip.Language.LangService.Instance.GetValue("HpSetting"), "SystemSettingView", new[] {
         new Page(Settings + ".Hardware", BarChip.Language.LangService.Instance.GetValue("UiHardwareSettings"), "HardwareView"), new Page(Settings + ".Database", BarChip.Language.LangService.Instance.GetValue("DbConfiguration"), "DataBaseView"),
         new Page(Settings + ".Storage", BarChip.Language.LangService.Instance.GetValue("UiDataStorage"), Available:false), new Page(Settings + ".Factory", BarChip.Language.LangService.Instance.GetValue("UiFactoryMode"), Available:false) }),
      new Group(Calibration, BarChip.Language.LangService.Instance.GetValue("HpCalibration"), "CalibrationView", new[] { new Page(Calibration, BarChip.Language.LangService.Instance.GetValue("HpCalibration"), "CalibrationView") }),
      new Group(Accounts, BarChip.Language.LangService.Instance.GetValue("HpMenuPolicy"), "PermissionManagementView", new[] { new Page(Users,BarChip.Language.LangService.Instance.GetValue("UiUsers")), new Page(Roles,BarChip.Language.LangService.Instance.GetValue("UiRoles")) })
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
