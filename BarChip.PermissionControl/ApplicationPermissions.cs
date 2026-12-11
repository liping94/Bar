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
      StationParameters = Parameters + ".Station", TemplateCsv = Parameters + ".TemplateCsv",
      CommonParameters = Parameters + ".Common",
      TestSettings = Settings + ".TestSettings",
      DataStorage = Settings + ".Storage",
      ParameterTransfer = Settings + ".ParameterTransfer",
      StationFlow = Parameters + ".Flow", ProductionPreflight = Parameters + ".Preflight",
      PlanConfiguration = "Test.PlanConfiguration", StationConfiguration = "Test.StationConfiguration",
      LogQuery = "Diagnostics.LogQuery";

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
      new Group(Operation, Language.LangService.Instance.GetValue("HpOperation"), "OperationView", new[] {
         new Page(Operation + ".Stations", Language.LangService.Instance.GetValue("CsvTemplateStation")), new Page(Operation + ".Chips", Language.LangService.Instance.GetValue("UiChipPicker")),
         new Page(Operation + ".Comparison", Language.LangService.Instance.GetValue("UiChartComparison")), new Page(Operation + ".Results", Language.LangService.Instance.GetValue("UiTestRecords")),
         new Page(Operation + ".Magazine", Language.LangService.Instance.GetValue("UiMagazine")) }),
      new Group(Parameters, Language.LangService.Instance.GetValue("HpParams"), "TestSettingView", new[] {
         new Page(CommonParameters, Language.LangService.Instance.GetValue("TsvMenuOther"), "CommonTestSettingsView"),
         new Page(Parameters + ".Test", Language.LangService.Instance.GetValue("TsvMenuTest"), "TestConditionView"),
         new Page(Parameters + ".Spectral", Language.LangService.Instance.GetValue("TsvMenuSpectral"), "SpectralConditionView"),
         new Page(Parameters + ".Divergence", Language.LangService.Instance.GetValue("TsvMenuDivergence"), "DivergenceConditionView"),
         new Page(Parameters + ".Ea", Language.LangService.Instance.GetValue("TsvMenuEa"), "EaConditionView"),
         new Page(Parameters + ".Soa", Language.LangService.Instance.GetValue("TsvMenuSoa"), "SoaConditionView"),
         new Page(Parameters + ".IrVr", Language.LangService.Instance.GetValue("TsvMenuIrVr"), "IrVrConditionView"),
         new Page(Parameters + ".Temperature", Language.LangService.Instance.GetValue("TsvMenuTemperature"), "TemperatureView"),
         new Page(Parameters + ".Qualification", Language.LangService.Instance.GetValue("TsvMenuQualification"), "QualificationView"),
         new Page(Parameters + ".Classification", Language.LangService.Instance.GetValue("TsvMenuClassification"), "ClassificationView"),
         new Page(Parameters + ".Curves", Language.LangService.Instance.GetValue("TsvMenuCurvilinear"), "CurvilinearView"),
         new Page(StationFlow, Language.LangService.Instance.GetValue("TsvMenuFlow"), "FlowConfigurationView"),

      }),
      new Group(PlanConfiguration, Language.LangService.Instance.GetValue("HpPlanConfiguration"), "PlanConfigurationView", new[] {
         new Page(ProductionPreflight, Language.LangService.Instance.GetValue("TsvMenuPreflight"), "ProductionPreflightView"),
         new Page(TemplateCsv, Language.LangService.Instance.GetValue("CsvTemplateTitle"), "CsvTemplateDesignerView") }),
      new Group(Settings, Language.LangService.Instance.GetValue("HpSetting"), "SystemSettingView", new[] {
         new Page(Settings + ".Hardware", Language.LangService.Instance.GetValue("UiHardwareSettings"), "HardwareView"), new Page(Settings + ".Database", Language.LangService.Instance.GetValue("DbConfiguration"), "DataBaseView"),
         new Page(TestSettings, Language.LangService.Instance.GetValue("MachineTestSettings"), "MachineTestSettingsView"),
         new Page(DataStorage, Language.LangService.Instance.GetValue("UiDataStorage"), "DataStorageView"),
         new Page(ParameterTransfer, Language.LangService.Instance.GetValue("TransferTitle"), "ParameterTransferView"),
         new Page(Settings + ".Factory", Language.LangService.Instance.GetValue("UiFactoryMode"), Available:false) }),
      new Group(Calibration, Language.LangService.Instance.GetValue("HpCalibration"), "CalibrationView", new[] { new Page(Calibration, Language.LangService.Instance.GetValue("HpCalibration"), "CalibrationView") }),
      new Group(LogQuery, Language.LangService.Instance.GetValue("UiLogQuery"), "LogQueryView", new[] { new Page(LogQuery, Language.LangService.Instance.GetValue("UiLogQuery"), "LogQueryView") }),
      new Group(Accounts, Language.LangService.Instance.GetValue("HpMenuPolicy"), "PermissionManagementView", new[] { new Page(Users,Language.LangService.Instance.GetValue("UiUsers")), new Page(Roles,Language.LangService.Instance.GetValue("UiRoles")) })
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
      "ConditionBaseView" => StationParameters,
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
      // 工位结构页沿用当前工位参数的叶子权限目录。
      StationConfiguration => Leaves(StationParameters),
      StationParameters => Groups.First(g => g.Code == Parameters).Pages.Where(p => p.Code != CommonParameters),
      _ => Groups.FirstOrDefault(g => g.Code == code)?.Pages ?? Pages.Where(p => p.Code == code)
   };

   /// <summary>
   /// 登记业务权限目录，保留已有身份、停用状态及外部规则。
   /// </summary>
   /// <param name="store">持久化存储。</param>
   public static void Register(IPermissionStore store)
   {
      var existing = store.GetModules().ToDictionary(m => m.Code, StringComparer.OrdinalIgnoreCase);
      foreach (var group in Groups)
      {
         if (!existing.TryGetValue(group.Code, out var parent))
         {
            parent = new ModuleDefinition("builtin:" + group.Code, group.Code, group.Name, ModuleType.Page, NavigationTarget: group.View);
            store.UpsertModule(parent); existing.Add(parent.Code, parent);
         }
         foreach (var (page, index) in group.Pages.Select((page, index) => (page, index)).Where(item => item.page.Code != group.Code))
         {
            if (existing.TryGetValue(page.Code, out var current))
            {
               // 菜单调整时移动内置权限节点，继续使用相同的 ID 和直接授权规则。
               if (current.Id != "builtin:" + page.Code) continue;
               // 已登记的存储占位页启用导航，沿用原权限 ID 和授权规则。
               var activateStorage = page.Code == DataStorage && current.NavigationTarget is null;
               if (activateStorage || current.ParentId != parent.Id || current.Name != page.Name || current.SortOrder != index)
                  store.UpsertModule(current with
                  {
                     ParentId = parent.Id,
                     Name = page.Name,
                     SortOrder = index,
                     NavigationTarget = activateStorage ? page.View : current.NavigationTarget,
                     IsEnabled = activateStorage || current.IsEnabled
                  });
               continue;
            }
            var module = new ModuleDefinition("builtin:" + page.Code, page.Code, page.Name, ModuleType.Page,
               parent.Id, page.View, SortOrder: index, IsEnabled: page.Available);
            store.UpsertModule(module); existing.Add(module.Code, module);
         }
      }
   }
}
