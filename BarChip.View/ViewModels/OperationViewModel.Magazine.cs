using System.Collections.ObjectModel;
using System.IO;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Models.Operation;
using BarChip.View.Uc.UcMatrix;
using BarChip.View.Utils;
using BarChip.View.ViewModels.Operation;
using CommunityToolkit.Mvvm.Input;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel
{
   private MagazineTypeCondition? _magazineType;
   private bool _publishingTypes;
   /// <summary>控制宽屏右侧料盒的显示，收起后让图表和结果表使用释放的宽度。</summary>
   public bool IsMagazineVisible { get; set => SetProperty(ref field, value); } = true;

   /// <summary>
   /// 料盒类型集合。
   /// </summary>
   public OperationCollection<MagazineTypeCondition> MagazineTypes { get; } = new();
   /// <summary>
   /// 当前选中的料盒类型。
   /// </summary>
   public MagazineTypeCondition? SelectedMagazineType
   {
      get;
      set
      {
         if (!_publishingTypes && (!CanChooseMagazine || value is null)) return;
         if (SetProperty(ref field, value) && !_publishingTypes && value is not null) SwitchMagazineCommand.Execute(value);
      }
   }
   /// <summary>
   /// 料盒排列方向。
   /// </summary>
   public MatrixArrangeDirection BoxDirection => _magazineType?.Direction ?? MatrixArrangeDirection.ColumnFirst;
   /// <summary>
   /// 料盒编号的起始角。
   /// </summary>
   public MatrixStartCorner BoxStartCorner => _magazineType?.StartCorner ?? MatrixStartCorner.TopLeft;
   /// <summary>
   /// 是否允许选择料盒。
   /// </summary>
   public bool CanChooseMagazine => CanEdit && !IsMagazineSettingsOpen;
   /// <summary>
   /// 料盒设置是否打开。
   /// </summary>
   public bool IsMagazineSettingsOpen
   {
      get;
      private set
      {
         if (!SetProperty(ref field, value)) return;
         RaisePropertyChanged(nameof(CanChooseMagazine)); SwitchMagazineCommand.NotifyCanExecuteChanged();
      }
   }
   /// <summary>
   /// 料盒编辑草稿。
   /// </summary>
   public OperationSettingsViewModel? MagazineDraft { get; private set => SetProperty(ref field, value); }
   /// <summary>
   /// 料盒错误信息。
   /// </summary>
   public string MagazineError { get; private set => SetProperty(ref field, value); } = "";

   /// <summary>
   /// 根据料盒配置创建独立的槽位显示数据。
   /// </summary>
   /// <param name="type">类型。</param>
   /// <param name="chipCount">本次发布使用的每根 Bar 的 Chip 数。</param>
   /// <param name="mode">执行或显示模式。</param>
   /// <param name="box">料盒配置。</param>
   /// <returns>符合本次执行条件的 Bar集合。</returns>
   private static OperationBarViewModel[] PrepareMagazine(MagazineTypeCondition type, int chipCount, OperationMode mode, string box)
      => Enumerable.Range(1, type.SlotCount).Select(no => new OperationBarViewModel(no, chipCount, box)
         { Mode = mode }).ToArray();

   private void OnSavedChipsPerBarChanged(object? sender, EventArgs args)
   {
      if (!_initialized || _savingSettings) return;
      if (_dispatcher.CheckAccess()) RefreshSavedMagazineLayout();
      else _dispatcher.BeginInvoke(new Action(RefreshSavedMagazineLayout));
   }

   private void RefreshSavedMagazineLayout()
   {
      if (Settings is not { } settings || Bars.FirstOrDefault()?.ChipCount == _context.SavedChipsPerBar) return;
      var type = settings.SelectedMagazine;
      PublishMagazine(type, PrepareMagazine(type, _context.SavedChipsPerBar, settings.Mode, $"{_boxSequence + 1:000}"));
   }
   /// <summary>
   /// 发布料盒。
   /// </summary>
   /// <param name="type">类型。</param>
   /// <param name="bars">Bar 记录集合。</param>
   private void PublishMagazine(MagazineTypeCondition type, IReadOnlyList<OperationBarViewModel> bars)
   {
      DisposeSignalSession();
      _magazineType = type; BoxColumns = type.Columns; BoxRows = type.Rows; _boxSequence++;
      Bars.Replace(bars); ResetMagazineSelection(); RefreshBarDisplay();
      SelectedBar = Bars.FirstOrDefault();
      ResultBars.Replace(new[] { new OperationFilter("", Language.LangService.Instance.GetValue("UiAllBars")) }
         .Concat(_records.Select(row => new OperationFilter(row.BarId.ToString(), $"{row.Box} / {row.BarName}")))
         .Concat(Bars.Select(bar => new OperationFilter(bar.Id.ToString(), $"{bar.Box} / {bar.Name}")))
         .DistinctBy(option => option.Key));
      PublishMagazineTypes(); NotifyState();
   }
   /// <summary>
   /// 发布料盒类型集合。
   /// </summary>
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
      foreach (var name in new[] { nameof(BoxDirection), nameof(BoxStartCorner) }) RaisePropertyChanged(name);
   }

   /// <summary>
   /// 复制当前运行设置用于弹窗编辑。
   /// </summary>
   /// <param name="isNew">是否为新建条目。</param>
   /// <returns>与当前运行配置隔离的设置草稿。</returns>
   internal OperationSettingsViewModel CreateSettingsDraft(bool isNew = false) => new(Settings!, !CanEdit, SaveSettingsAsync, isNew);
   /// <summary>
   /// 打开配置参数。
   /// </summary>
   [RelayCommand(CanExecute = nameof(IsReady))]
   private void OpenSettings() => ShowMagazineSettings(false);
   /// <summary>
   /// 开始创建新的料盒类型。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanEdit))]
   private void NewMagazineType() => ShowMagazineSettings(true);
   /// <summary>
   /// 显示料盒配置编辑窗口。
   /// </summary>
   /// <param name="isNew">是否为新建条目。</param>
   private void ShowMagazineSettings(bool isNew)
   {
      if (!PermissionControl.PermissionSession.Current.CanAccess("Test.Operation.Magazine")) return;
      if (MagazineDraft?.IsSaving == true) return;
      MagazineError = "";
      MagazineDraft = CreateSettingsDraft(isNew);
      if (isNew)
      {
         var number = 1;
         while (MagazineTypes.Any(t => t.Name == Language.LangService.Instance.Format("UiMagazine0", number))) number++;
         MagazineDraft.Name = Language.LangService.Instance.Format("UiMagazine0", number);
      }
      MagazineDraft.CloseAction = CloseMagazineSettings;
      IsMagazineSettingsOpen = true;
   }
   /// <summary>
   /// 关闭浮层。
   /// </summary>
   [RelayCommand]
   private void CloseOverlays()
   {
      if (IsChartExpanded) { CloseChart(); return; }
      if (IsYieldOpen) { CloseYield(); return; }
      if (IsDockMaximized) ToggleDockMaximize();
      CloseMagazineSettings();
   }
   /// <summary>
   /// 关闭料盒设置。
   /// </summary>
   [RelayCommand]
   private void CloseMagazineSettings()
   {
      if (MagazineDraft?.IsSaving == true) return;
      IsMagazineSettingsOpen = false; MagazineDraft = null;
   }
   /// <summary>
   /// 切换料盒类型并重建槽位数据。
   /// </summary>
   /// <param name="type">类型。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   [RelayCommand(CanExecute = nameof(CanChooseMagazine))]
   private async Task SwitchMagazineAsync(MagazineTypeCondition? type)
   {
      if (type is null || !CanChooseMagazine || type.Id == Settings?.SelectedMagazineTypeId) return;
      MagazineError = "";
      try { await SaveMagazineAsync(type, false); }
      catch (Exception ex) { MagazineError = ex.GetBaseException().Message; }
      finally { PublishMagazineTypes(); }
   }
   /// <summary>
   /// 保存配置参数。
   /// </summary>
   /// <param name="draft">未保存的编辑草稿。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   private Task SaveSettingsAsync(OperationSettingsViewModel draft) => SaveMagazineAsync(draft.CreateType(), draft.IsNew);
   /// <summary>
   /// 保存料盒。
   /// </summary>
   /// <param name="type">类型。</param>
   /// <param name="isNew">是否为新建条目。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   private async Task SaveMagazineAsync(MagazineTypeCondition type, bool isNew)
   {
      PermissionControl.PermissionSession.Current.Demand("Test.Operation.Magazine");
      if (!CanEdit) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiMagazineSettingsCannotChangeDuringTesting"));
      type.Validate();
      var settings = Settings!;
      if (settings.MagazineTypes.Any(t => t.Id != type.Id && string.Equals(t.Name.Trim(), type.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
         throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiMagazineNameAlreadyExists"));
      var exists = settings.MagazineTypes.Any(t => t.Id == type.Id);
      if (isNew ? exists : !exists) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiMagazineTypeChangedReopenSettings"));
      _savingSettings = true; NotifyState();
      var previous = (settings.MagazineColumns, settings.SlotsPerColumn, settings.MagazineTypes, settings.SelectedMagazineTypeId);
      try
      {
         OperationBarViewModel[]? prepared = null;
         if (_magazineType?.Id != type.Id || !_magazineType.HasSameLayout(type) || Bars.FirstOrDefault()?.ChipCount != type.ChipsPerBar)
         {
            var mode = settings.Mode; var box = $"{_boxSequence + 1:000}";
            var chipCount = type.ChipsPerBar;
            prepared = await Task.Run(() => PrepareMagazine(type, chipCount, mode, box));
         }
         var types = settings.MagazineTypes.Select(t => t.Id == type.Id ? type : t).ToList();
         if (isNew) types.Add(type);
         settings.MagazineTypes = new ObservableCollection<MagazineTypeCondition>(types);
         settings.SelectedMagazineTypeId = type.Id;
         (settings.MagazineColumns, settings.SlotsPerColumn) = (type.Columns, type.Rows);
         if (!await _context.SaveAsync()) throw new IOException(Language.LangService.Instance.GetValue("UiFailedToSaveMagazineSettings"));
         if (prepared is not null)
         {
            if (prepared[0].ChipCount != _context.SavedChipsPerBar)
               prepared = PrepareMagazine(type, _context.SavedChipsPerBar, settings.Mode, prepared[0].Box);
            PublishMagazine(type, prepared);
         }
         else if (Bars.FirstOrDefault()?.ChipCount != _context.SavedChipsPerBar) RefreshSavedMagazineLayout();
         else PublishMagazineTypes();
      }
      catch
      {
         (settings.MagazineColumns, settings.SlotsPerColumn, settings.MagazineTypes, settings.SelectedMagazineTypeId) = previous;
         throw;
      }
      finally { _savingSettings = false; NotifyState(); }
   }
}
