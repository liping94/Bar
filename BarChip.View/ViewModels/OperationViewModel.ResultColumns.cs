using System.Diagnostics;
using System.IO;
using BarChip.Language;
using BarChip.PermissionControl;
using BarChip.View.Conditions;
using BarChip.View.Models.Operation;
using BarChip.View.Services.Operation;
using BarChip.View.ViewModels.Operation;
using BarChip.View.Views;
using CommunityToolkit.Mvvm.Input;
using FileOperation;
using HandyControl.Tools.Extension;
using Dialog = HandyControl.Controls.Dialog;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel
{
   private const string ResultPaletteKey = "OperationResultPalette";
   private IReadOnlyDictionary<Guid, IReadOnlyList<OperationResultColumn>> _configuredResultFields =
      new Dictionary<Guid, IReadOnlyList<OperationResultColumn>>();
   private OperationResultScopeOption? _selectedResultStation;
   private long _resultModelGeneration;
   private OperationResultPalette _resultPalette = new();
   private Task? _resultPaletteInitialization;

   public IReadOnlyList<OperationResultScopeOption> ResultStations
   {
      get;
      private set => SetProperty(ref field, value);
   } = [];
   private Guid? ResultStationId => _selectedResultStation?.StationId;

   private async Task LoadResultPaletteAsync()
   {
      try
      {
         _resultPalette = (await LocalStorage.Instance.GetAsync<OperationResultPalette>(ResultPaletteKey))?.Normalize() ?? new();
      }
      catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
      {
         Trace.TraceWarning("Could not load test record colors: {0}", error.Message);
      }
   }

   private void SynchronizeResultFields(IEnumerable<StationCondition> stations)
   {
      var configured = stations.ToArray();
      var names = configured.ToLookup(station => station.Info?.Description ?? "", StringComparer.CurrentCultureIgnoreCase);
      // 同一型号保留选择。初次加载或切换型号优先使用配置中的第一个工位。
      var preserveSelection = _resultModelGeneration == _context.ModelGeneration;
      _resultModelGeneration = _context.ModelGeneration;
      _configuredResultFields = configured.ToDictionary(station => station.Id, OperationResultFieldCatalogue.StationFields);
      ResultStations = configured.Select(station =>
      {
         var name = station.Info?.Description;
         name = string.IsNullOrWhiteSpace(name) ? LangService.Instance.Format("UiStation02", (station.Info?.Index ?? 0) + 1) : name;
         if (names[name].Count() > 1) name = $"{name} · {station.Id.ToString("N")[..8]}";
         return new OperationResultScopeOption(station.Id, name, SelectResultStation);
      }).ToArray();
      var selected = preserveSelection ? ResultStations.FirstOrDefault(option => option.StationId == ResultStationId) : null;
      SelectResultStation(selected ?? ResultStations.FirstOrDefault());
   }

   private void SelectResultStation(OperationResultScopeOption? station)
   {
      if (station is not null && !ResultStations.Contains(station)) return;
      var stationChanged = ResultStationId != station?.StationId;
      if (!ReferenceEquals(_selectedResultStation, station))
      {
         _selectedResultStation?.SetSelected(false);
         _selectedResultStation = station;
         station?.SetSelected(true);
      }
      RefreshResultColumns();
      if (stationChanged) RefreshResults();
   }

   private bool CanOpenResultColumns() => IsReady && !_switchingModel
      && PermissionSession.Current.CanAccess(ApplicationPermissions.Operation + ".Results");

   [RelayCommand(CanExecute = nameof(CanOpenResultColumns))]
   private async Task OpenResultColumnsAsync()
   {
      if (!CanOpenResultColumns() || _context.Condition is not { } condition) return;
      var editor = new OperationResultColumnsViewModel(ResultStations, _configuredResultFields,
         ResultStationId, condition.ResultColumnLayout, _resultPalette,
         (layout, palette) => SaveResultViewAsync(condition, layout, palette), _notifications);
      await Dialog.Show(new OperationResultColumnsView { DataContext = editor }, "HomePage").GetResultAsync<bool>();
   }

   private async Task SaveResultViewAsync(ProcessCondition condition, OperationResultLayout? layout, OperationResultPalette palette)
   {
      PermissionSession.Current.Demand(ApplicationPermissions.Operation + ".Results");
      if (!ReferenceEquals(_context.Condition, condition))
         throw new InvalidOperationException(LangService.Instance.GetValue("UiOperationResultPlanChanged"));

      if (!OperationResultLayout.SameLayout(condition.ResultColumnLayout, layout))
      {
         await _context.SaveResultColumnsAsync(condition, layout);
         RefreshResultColumns();
      }
      if (_resultPalette == palette) return;
      try
      {
         if (!await LocalStorage.Instance.WriteAsync(ResultPaletteKey, palette)) throw new IOException();
      }
      catch (Exception error) when (error is IOException or UnauthorizedAccessException)
      {
         // 布局与显示偏好属于两个文件。失败后草稿仍可重试，已提交的布局无需再写一次。
         throw new IOException(LangService.Instance.GetValue("UiOperationResultPaletteSaveFailed"), error);
      }
      _resultPalette = palette;
      RefreshResultColumns();
   }

   private void RefreshResultColumns()
   {
      var fields = ResultStationId is { } stationId ? _configuredResultFields.GetValueOrDefault(stationId) : null;
      var columns = OperationResultFieldCatalogue.VisibleColumns(_context.Condition?.ResultColumnLayout,
         ResultStationId, fields ?? [], _resultPalette);
      if (!ResultColumns.SequenceEqual(columns)) ResultColumns = columns;
   }
}
