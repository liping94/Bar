using System.Collections.ObjectModel;
using System.IO;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Uc.UcMatrix;
using CommunityToolkit.Mvvm.Input;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel
{
   private MagazineTypeCondition? _magazineType;
   private bool _publishingTypes;
   public OperationCollection<MagazineTypeCondition> MagazineTypes { get; } = new();
   public MagazineTypeCondition? SelectedMagazineType
   {
      get;
      set
      {
         if (!_publishingTypes && (!CanChooseMagazine || value is null)) return;
         if (SetProperty(ref field, value) && !_publishingTypes && value is not null) SwitchMagazineCommand.Execute(value);
      }
   }
   public MatrixArrangeDirection BoxDirection => _magazineType?.Direction ?? MatrixArrangeDirection.ColumnFirst;
   public MatrixStartCorner BoxStartCorner => _magazineType?.StartCorner ?? MatrixStartCorner.TopLeft;
   public double MagazineMinWidth => BoxColumns * 90;
   public string MagazineSummary => $"{BoxRows} 行 × {BoxColumns} 列 · {Bars.Count} 孔 · {Settings?.ChipsPerBar ?? 24} Chip / Bar";
   public string MagazineOrder => $"{(BoxDirection == MatrixArrangeDirection.RowFirst ? "横向" : "纵向")} · {BoxStartCorner switch
      { MatrixStartCorner.TopRight => "右上", MatrixStartCorner.BottomLeft => "左下", MatrixStartCorner.BottomRight => "右下", _ => "左上" }}起点";
   public bool CanChooseMagazine => CanEdit && !IsMagazineSettingsOpen;
   public bool IsMagazineSettingsOpen
   {
      get;
      private set
      {
         if (!SetProperty(ref field, value)) return;
         RaisePropertyChanged(nameof(CanChooseMagazine)); SwitchMagazineCommand.NotifyCanExecuteChanged();
      }
   }
   public OperationSettingsViewModel? MagazineDraft { get; private set => SetProperty(ref field, value); }
   public string MagazineError { get; private set => SetProperty(ref field, value); } = "";

   private static OperationBarViewModel[] PrepareMagazine(MagazineTypeCondition type, int chips, OperationMode mode, string box)
   {
      type.Validate();
      if (chips is < 1 or > 1000) throw new InvalidOperationException("每根 Bar 的 Chip 数应为 1–1000。");
      return Enumerable.Range(1, type.SlotCount).Select(no => new OperationBarViewModel(no, chips, box)
         { Mode = mode }).ToArray();
   }
   private void PublishMagazine(MagazineTypeCondition type, IReadOnlyList<OperationBarViewModel> bars)
   {
      _magazineType = type; BoxColumns = type.Columns; BoxRows = type.Rows; _boxSequence++;
      Bars.Replace(bars); SlotInput = ""; RefreshBarDisplay();
      SelectedResult = null; SelectedBar = Bars.FirstOrDefault();
      ResultBars.Replace(new[] { new OperationFilter("", "全部 Bar") }.Concat(_records.Select(r => r.Bar).Concat(Bars)
         .DistinctBy(b => b.Id).Select(b => new OperationFilter(b.Id.ToString(), $"{b.Box} / {b.Name}"))));
      PublishMagazineTypes(); NotifyState();
   }
   private void PublishMagazineTypes()
   {
      _publishingTypes = true;
      try
      {
         MagazineTypes.Replace(Settings!.MagazineTypes);
         SelectedMagazineType = MagazineTypes.Single(t => t.Id == Settings.SelectedMagazineTypeId);
         _magazineType = SelectedMagazineType;
      }
      finally { _publishingTypes = false; }
      foreach (var name in new[] { nameof(BoxDirection), nameof(BoxStartCorner), nameof(MagazineMinWidth), nameof(MagazineSummary), nameof(MagazineOrder) }) RaisePropertyChanged(name);
   }

   internal OperationSettingsViewModel CreateSettingsDraft(bool isNew = false) => new(Settings!, !CanEdit, SaveSettingsAsync, isNew);
   [RelayCommand(CanExecute = nameof(IsReady))]
   private void OpenSettings() => ShowMagazineSettings(false);
   [RelayCommand(CanExecute = nameof(CanEdit))]
   private void NewMagazineType() => ShowMagazineSettings(true);
   private void ShowMagazineSettings(bool isNew)
   {
      if (MagazineDraft?.IsSaving == true) return;
      MagazineError = "";
      MagazineDraft = CreateSettingsDraft(isNew);
      if (isNew)
      {
         var number = 1;
         while (MagazineTypes.Any(t => t.Name == $"料盒 {number}")) number++;
         MagazineDraft.Name = $"料盒 {number}";
      }
      MagazineDraft.CloseAction = CloseMagazineSettings;
      IsMagazineSettingsOpen = true;
   }
   [RelayCommand]
   private void CloseOverlays()
   {
      if (IsChartExpanded) { CloseChart(); return; }
      if (IsDockMaximized) ToggleDockMaximize();
      CloseYield(); CloseMagazineSettings();
   }
   [RelayCommand]
   private void CloseMagazineSettings()
   {
      if (MagazineDraft?.IsSaving == true) return;
      IsMagazineSettingsOpen = false; MagazineDraft = null;
   }
   [RelayCommand(CanExecute = nameof(CanChooseMagazine))]
   private async Task SwitchMagazineAsync(MagazineTypeCondition? type)
   {
      if (type is null || !CanChooseMagazine || type.Id == Settings?.SelectedMagazineTypeId) return;
      MagazineError = "";
      try { await SaveMagazineAsync(type, Settings!.ChipsPerBar, false); }
      catch (Exception ex) { MagazineError = ex.GetBaseException().Message; }
      finally { PublishMagazineTypes(); }
   }
   private Task SaveSettingsAsync(OperationSettingsViewModel draft) => SaveMagazineAsync(draft.CreateType(), draft.ChipsValue, draft.IsNew);
   private async Task SaveMagazineAsync(MagazineTypeCondition type, int chips, bool isNew)
   {
      if (!CanEdit) throw new InvalidOperationException("测试期间不能修改料盒设置。");
      type.Validate();
      var settings = Settings!;
      if (settings.MagazineTypes.Any(t => t.Id != type.Id && string.Equals(t.Name.Trim(), type.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
         throw new InvalidOperationException("料盒名称已存在。");
      var exists = settings.MagazineTypes.Any(t => t.Id == type.Id);
      if (isNew ? exists : !exists) throw new InvalidOperationException("料盒类型已变更，请重新打开设置。");
      _savingSettings = true; NotifyState();
      var previous = (settings.MagazineColumns, settings.SlotsPerColumn, settings.ChipsPerBar, settings.MagazineTypes, settings.SelectedMagazineTypeId);
      try
      {
         OperationBarViewModel[]? prepared = null;
         if (_magazineType?.Id != type.Id || !_magazineType.HasSameLayout(type) || chips != settings.ChipsPerBar)
         {
            var mode = settings.Mode; var box = $"{_boxSequence + 1:000}";
            prepared = await Task.Run(() => PrepareMagazine(type, chips, mode, box));
         }
         var types = settings.MagazineTypes.Select(t => t.Id == type.Id ? type : t).ToList();
         if (isNew) types.Add(type);
         settings.MagazineTypes = new ObservableCollection<MagazineTypeCondition>(types);
         settings.SelectedMagazineTypeId = type.Id;
         (settings.MagazineColumns, settings.SlotsPerColumn, settings.ChipsPerBar) = (type.Columns, type.Rows, chips);
         if (!await _context.SaveAsync()) throw new IOException("保存料盒设置失败。");
         if (prepared is not null) PublishMagazine(type, prepared); else PublishMagazineTypes();
      }
      catch
      {
         (settings.MagazineColumns, settings.SlotsPerColumn, settings.ChipsPerBar, settings.MagazineTypes, settings.SelectedMagazineTypeId) = previous;
         throw;
      }
      finally { _savingSettings = false; NotifyState(); }
   }
}
