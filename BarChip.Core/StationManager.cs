using BarChip.Core.Enums;
using BarChip.Core.Interfaces;
using BarChip.Core.Models;

namespace BarChip.Core;

public sealed class StationManager
{
   private readonly object _syncRoot = new();
   private readonly Dictionary<string, IWorkStation> _stations = new(StringComparer.OrdinalIgnoreCase);

   public IReadOnlyCollection<IWorkStation> Stations
   {
      get
      {
         lock (_syncRoot)
         {
            return _stations.Values.ToList();
         }
      }
   }

   public void AddStation(IWorkStation station)
   {
      ArgumentNullException.ThrowIfNull(station);

      lock (_syncRoot)
      {
         var key = BuildKey(station.StationMode, station.Prefix, station.StationNo);
         if (!_stations.TryAdd(key, station))
         {
            throw new InvalidOperationException($"工位已存在：{key}");
         }
      }
   }

   public void AddStationRange(IEnumerable<IWorkStation> stations)
   {
      foreach (var station in stations)
      {
         AddStation(station);
      }
   }

   public void AddStations(IEnumerable<IWorkStation> stations)
   {
      ArgumentNullException.ThrowIfNull(stations);

      foreach (var station in stations)
      {
         AddStation(station);
      }
   }

   public bool RemoveStation(StationMode mode, string prefix)
   {
      return RemoveStation(mode, prefix, 1);
   }

   public bool RemoveStation(StationMode mode, string prefix, int stationNo)
   {
      lock (_syncRoot)
      {
         return _stations.Remove(BuildKey(mode, prefix, stationNo));
      }
   }

   public IWorkStation? GetStation(StationMode mode, string prefix)
   {
      return GetStation(mode, prefix, 1);
   }

   public IWorkStation? GetStation(StationMode mode, string prefix, int stationNo)
   {
      lock (_syncRoot)
      {
         return _stations.GetValueOrDefault(BuildKey(mode, prefix, stationNo));
      }
   }

   public IReadOnlyList<IWorkStation> GetStations(StationMode mode, string prefix)
   {
      if (string.IsNullOrWhiteSpace(prefix))
      {
         throw new ArgumentException("工位标识不能为空。", nameof(prefix));
      }

      lock (_syncRoot)
      {
         return _stations.Values
            .Where(station =>
               station.StationMode == mode &&
               string.Equals(station.Prefix, prefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(station => station.StationNo)
            .ToList();
      }
   }

   public Task<StationRunResult[]> RunAllAsync(CancellationToken cancellationToken = default)
   {
      var stations = GetStationSnapshot();
      return Task.WhenAll(stations.Select(station => station.RunAsync(cancellationToken)));
   }

   public void CancelAll()
   {
      foreach (var station in GetStationSnapshot())
      {
         station.Cancel();
      }
   }

   public void ResetAll()
   {
      foreach (var station in GetStationSnapshot())
      {
         station.Reset();
      }
   }

   private List<IWorkStation> GetStationSnapshot()
   {
      lock (_syncRoot)
      {
         return _stations.Values.ToList();
      }
   }

   private static string BuildKey(StationMode mode, string prefix)
   {
      return BuildKey(mode, prefix, 1);
   }

   private static string BuildKey(StationMode mode, string prefix, int stationNo)
   {
      if (string.IsNullOrWhiteSpace(prefix))
      {
         throw new ArgumentException("工位标识不能为空。", nameof(prefix));
      }

      if (stationNo <= 0)
      {
         throw new ArgumentOutOfRangeException(nameof(stationNo), "工位编号必须从 1 开始。");
      }

      return $"{prefix}:{mode}:{stationNo}";
   }
}


