using Prism.Mvvm;

namespace BarChip.View.Services.Stations;

/// <summary>
/// 跨一级配置页面保留当前工位；只保存稳定 ID，不复制工位配置。
/// </summary>
public sealed class StationSelectionStore : BindableBase
{
   private Guid? _stationId;

   /// <summary>
   /// 当前选中的工位 ID。
   /// </summary>
   public Guid? StationId
   {
      get => _stationId;
      set => SetProperty(ref _stationId, value);
   }
}
