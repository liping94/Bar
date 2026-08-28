using System.Collections;
using BarChip.Core.Enums;
using BarChip.Core.Interfaces;

namespace BarChip.Core;

public sealed class StationLine : IReadOnlyList<IWorkStation>
{
   private readonly IWorkStation[] _stations;

   public StationLine(int count, Func<int, IWorkStation> factory)
      : this(CreateStations(count, factory))
   {
   }

   public StationLine(IEnumerable<IWorkStation> stations)
   {
      ArgumentNullException.ThrowIfNull(stations);

      var stationArray = stations.ToArray();
      if (stationArray.Length == 0)
      {
         throw new ArgumentException("工位集合不能为空。", nameof(stations));
      }

      if (stationArray.Any(station => station is null))
      {
         throw new ArgumentException("工位集合中不能包含空值。", nameof(stations));
      }

      _stations = stationArray.OrderBy(station => station.StationNo).ToArray();
      ValidateStations(_stations);
   }

   public int Count => _stations.Length;
   public IReadOnlyList<IWorkStation> Stations => _stations;

   public IWorkStation Station1 => this[1];
   public IWorkStation Station2 => this[2];
   public IWorkStation Station3 => this[3];

   public IWorkStation this[int stationNo]
   {
      get
      {
         if (stationNo <= 0 || stationNo > _stations.Length)
         {
            throw new ArgumentOutOfRangeException(
               nameof(stationNo),
               $"工位编号必须在 1 到 {_stations.Length} 之间。");
         }

         return _stations[stationNo - 1];
      }
   }

   public static StationLine Create(StationMode mode, int count, string prefix = "H")
   {
      return new StationLine(count, stationNo => new WorkStation(mode, stationNo, prefix));
   }

   public IEnumerator<IWorkStation> GetEnumerator()
   {
      return ((IEnumerable<IWorkStation>)_stations).GetEnumerator();
   }

   IEnumerator IEnumerable.GetEnumerator()
   {
      return GetEnumerator();
   }

   private static IEnumerable<IWorkStation> CreateStations(int count, Func<int, IWorkStation> factory)
   {
      if (count <= 0)
      {
         throw new ArgumentOutOfRangeException(nameof(count), "工位数量必须大于 0。");
      }

      ArgumentNullException.ThrowIfNull(factory);

      for (var stationNo = 1; stationNo <= count; stationNo++)
      {
         yield return factory(stationNo);
      }
   }

   private static void ValidateStations(IWorkStation[] stations)
   {
      for (var index = 0; index < stations.Length; index++)
      {
         var station = stations[index] ?? throw new ArgumentException("工位集合中不能包含空值。", nameof(stations));
         var expectedNo = index + 1;

         if (station.StationNo != expectedNo)
         {
            throw new ArgumentException(
               $"工位编号必须从 1 开始且连续，当前缺少或错位的编号是 {expectedNo}。",
               nameof(stations));
         }
      }
   }
}
