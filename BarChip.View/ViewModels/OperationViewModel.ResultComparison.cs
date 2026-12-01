using System.IO;
using BarChip.Common.Models;
using BarChip.Common.Serialization;
using BarChip.Language;
using BarChip.PermissionControl;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Services.Operation;
using BarChip.View.ViewModels.Operation;
using BarChip.View.Views;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;
using HandyControl.Tools.Extension;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel
{
   private OperationResultComparisonViewModel? _openResultComparison;
   private static string ResultPermission => ApplicationPermissions.Operation + ".Results";

   public OperationResultRowViewModel? SelectedResultRecord
   {
      get;
      set
      {
         if (SetProperty(ref field, value)) OpenResultComparisonCommand.NotifyCanExecuteChanged();
      }
   }

   private bool CanOpenResultComparison() => IsReady && !_switchingModel
      && SelectedResultRecord is { Mode: OperationMode.Sequential, Result.TestRunId: var runId }
      && runId != Guid.Empty && PermissionSession.Current.CanAccess(ResultPermission);

   [RelayCommand(CanExecute = nameof(CanOpenResultComparison))]
   private async Task OpenResultComparisonAsync()
   {
      if (!CanOpenResultComparison() || SelectedResultRecord is not { } anchor) return;
      var generation = _context.ModelGeneration;
      var runId = anchor.Result.TestRunId;
      try
      {
         var runs = await _resultStore.FindRunsAsync([runId]);
         var run = runs.SingleOrDefault();
         if (!CanShowComparison()) return;
         if (run is null || run.BarId != anchor.BarId || run.ExpectedStations.All(station => station.StationId != anchor.StationId))
            throw new InvalidDataException("测试记录缺少对应的生产轮次快照。");
         if (run.Independent == true || run.ExpectedStations.Count < 2)
         {
            Growl.Warning(new GrowlInfo
            {
               Message = LangService.Instance.GetValue("UiOperationCompareRequiresLineRun"),
               Token = "HomePage",
               ShowDateTime = false
            });
            return;
         }

         var results = await LoadResults(CancellationToken.None);
         if (!CanShowComparison()) return;
         var fields = GetRunStationFields(run);
         var comparison = new OperationResultComparisonViewModel(anchor.Result, run, anchor.Slot, fields, _context.Condition?.ResultColumnLayout,
            _resultPalette, results, LoadResults);
         _openResultComparison = comparison;
         await Dialog.Show(new OperationResultComparisonView { DataContext = comparison }, "HomePage").GetResultAsync<bool>();
      }
      catch (Exception error)
      {
         if (CanShowComparison()) OperationResultComparisonViewModel.ShowLoadError(error);
      }
      finally { _openResultComparison = null; }

      bool CanShowComparison() => _active && IsReady && !_switchingModel && generation == _context.ModelGeneration
         && PermissionSession.Current.CanAccess(ResultPermission);

      Task<IReadOnlyList<ResultItem>> LoadResults(CancellationToken token)
      {
         PermissionSession.Current.Demand(ResultPermission);
         return _resultStore.ChipResultsAsync(runId, anchor.BarId, anchor.ChipNumber, token);
      }
   }

   private static IReadOnlyDictionary<Guid, IReadOnlyList<OperationResultColumn>> GetRunStationFields(BarTestRun run)
   {
      // 布局使用当前显示偏好，实际测点以运行时冻结配置为准，避免用修改后的点解释历史测量。
      var stationIds = run.ExpectedStations.Select(station => station.StationId).ToHashSet();
      var serializer = JsonSerializer.Create(ConfigurationJson.CreateSettings());
      var stations = JObject.Parse(run.ConfigurationJson)["Conditions"]?["StationConditions"]?.ToObject<List<StationCondition>>(serializer)
         ?? throw new InvalidDataException("生产轮次缺少工位配置快照。");
      return stations.Where(station => stationIds.Contains(station.Id))
         .ToDictionary(station => station.Id, OperationResultFieldCatalogue.StationFields);
   }
}
