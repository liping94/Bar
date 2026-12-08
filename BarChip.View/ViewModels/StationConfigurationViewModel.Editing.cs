using BarChip.Flow.Configuration;
using BarChip.Flow.Scripting;
using BarChip.View.Services.Devices;
using System.IO;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.Store;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public partial class StationConfigurationViewModel
{
   private readonly AppContext _context;
   private readonly HardwareService _hardware;
   private readonly Dictionary<Guid, StationEdit> _edits = new();
   private bool _applying;
   private sealed record StationEdit(StationCondition Station, StationInfoViewModel Editor)
   {
      public string Baseline { get; set; } = Fingerprint(Editor.ReadDraft());
      public bool IsDirty => Fingerprint(Editor.ReadDraft()) != Baseline;
   }
   private sealed record EditCheckpoint(StationCondition Station, StationInfoBase Input, string Baseline,
      Dictionary<Guid, string> OriginalKeys, string Error);

   public StationInfoViewModel? Editor { get; private set => SetProperty(ref field, value); }
   public bool CanEdit => Workspace.AddStationCommand.CanExecute(null);
   public bool HasUnsavedChanges => _edits.Values.Any(edit => IsCurrentModel(edit) && edit.IsDirty);
   public bool HasChanges => HasUnsavedChanges || Workspace.HasStationChanges;

   [RelayCommand(CanExecute = nameof(CanEdit))]
   private void AddStation()
   {
      if (!CanEdit || Stations is null) return;
      var number = Stations.Count + 1;
      while (Stations.Any(s => s.Info?.Description == Language.LangService.Instance.Format("UiStation02", number))) number++;
      Workspace.AddStation(new() { Description = Language.LangService.Instance.Format("UiStation02", number), Prefix = "",
         LabelColor = StationLabelColors.Next(Stations.Select(s => s.Info?.LabelColor ?? StationLabelColors.ForIndex(0))),
         Index = Stations.Select(s => s.Info?.Index ?? -1).DefaultIfEmpty(-1).Max() + 1 });
      CurrentTab = "Basic";
   }

   private bool IsCurrentModel(StationEdit edit) => _context.Condition?.StationConditions.Contains(edit.Station) == true;
   private static string Fingerprint(StationInfoBase input) => JsonConvert.SerializeObject(new
   {
      input.Description, input.Prefix, input.Index, input.LabelColor, input.IsEnabled,
      Bindings = input.DeviceBindings.OrderBy(b => b.Id), input.SourceAssignments
   });

   private StationEdit CreateEdit(StationCondition station, StationInfoBase input)
   {
      var editor = new StationInfoViewModel(_mapper);
      editor.Initialize(input, _hardware, key => station.FlowConfiguration?.Nodes
         .Where(n => StationDeviceUsage.Find(n).Any(r => r.Key == key))
         .Select(n => n.Name).Distinct().ToArray() ?? Array.Empty<string>());
      editor.Changed += EditorChanged;
      return new(station, editor);
   }

   private void SelectEditor()
   {
      Editor?.CancelColorCommand.Execute(null);
      Editor?.DismissDevicePicker();
      foreach (var pair in _edits.Where(p => !IsCurrentModel(p.Value)).ToArray()) RemoveEdit(pair.Key);
      if (CurrentStation is not { Info: { } info } station) { Editor = null; NotifyDraftState(); return; }
      if (!_edits.TryGetValue(station.Id, out var edit)) _edits.Add(station.Id, edit = CreateEdit(station, info));
      Editor = edit.Editor;
      NotifyDraftState();
   }

   private void RemoveEdit(Guid id)
   {
      if (!_edits.Remove(id, out var edit)) return;
      edit.Editor.Changed -= EditorChanged; edit.Editor.Dispose();
   }

   private void EditorChanged(object? sender, EventArgs e) => NotifyDraftState();
   private void NotifyDraftState()
   {
      RaisePropertyChanged(nameof(HasChanges)); RaisePropertyChanged(nameof(HasUnsavedChanges));
      RaisePropertyChanged(nameof(CanEdit));
   }

   private void StationChanged(object? sender, StationConfigurationChangedEventArgs e)
   {
      if (_applying || !_edits.TryGetValue(e.StationId, out var edit) || edit.IsDirty) return;
      RemoveEdit(e.StationId);
      if (CurrentStation?.Id == e.StationId) SelectEditor();
   }

   private void Apply(StationEdit edit, StationInfoBase input)
   {
      _applying = true;
      try
      {
         Workspace.UpdateStation(edit.Station, input);
         edit.Editor.AcceptChanges(input);
         edit.Baseline = Fingerprint(edit.Editor.ReadDraft());
      }
      finally { _applying = false; }
      NotifyDraftState();
   }

   private bool ApplyCurrentDraft()
   {
      if (CurrentStation is null || !_edits.TryGetValue(CurrentStation.Id, out var edit) || !edit.IsDirty) return true;
      if (!CanEdit || !edit.Editor.TryGetResult(out var input)) return false;
      Apply(edit, input!); return true;
   }

   public void PrepareSave()
   {
      var pending = _edits.Values.Where(edit => IsCurrentModel(edit) && edit.IsDirty).ToArray();
      if (pending.Length == 0) return;
      if (!CanEdit) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiYourAccountCannotSaveStationChanges"));
      // 全部工位先校验，再提交；错误留在对应工位的页面中。
      var validated = new List<(StationEdit Edit, StationInfoBase Input)>();
      foreach (var edit in pending)
      {
         if (!edit.Editor.TryGetResult(out var input))
         {
            CurrentStation = edit.Station; CurrentTab = "Basic";
            throw new InvalidOperationException($"{edit.Station.Info?.Description}：{edit.Editor.ErrorMessage}");
         }
         validated.Add((edit, input!));
      }
      foreach (var (edit, input) in validated) Apply(edit, input);
   }

   public async Task SavePendingAsync()
   {
      PrepareSave();
      if (_context.HasUnsavedCondition && !await _context.SaveAsync()) throw new IOException(Language.LangService.Instance.GetValue("UiFailedToSaveStationConfigurationChangesAreRetained"));
   }

   public Task ReloadForModelAsync()
   {
      foreach (var id in _edits.Keys.ToArray()) RemoveEdit(id);
      Editor = null; NotifyDraftState();
      return Task.CompletedTask;
   }

   public object CaptureDraft() => _edits.Values.Select(edit => new EditCheckpoint(edit.Station,
      edit.Editor.ReadDraft(), edit.Baseline, edit.Editor.AllBindings.ToDictionary(row => row.Id, row => row.OriginalKey),
      edit.Editor.ErrorMessage)).ToArray();

   public void RestoreDraft(object checkpoint)
   {
      foreach (var id in _edits.Keys.ToArray()) RemoveEdit(id);
      foreach (var saved in (EditCheckpoint[])checkpoint)
      {
         var edit = CreateEdit(saved.Station, saved.Input); edit.Baseline = saved.Baseline;
         foreach (var row in edit.Editor.AllBindings) row.OriginalKey = saved.OriginalKeys[row.Id];
         edit.Editor.ReportError(saved.Error); _edits.Add(saved.Station.Id, edit);
      }
      SelectEditor();
   }
}
