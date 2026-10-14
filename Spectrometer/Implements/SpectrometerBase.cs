using BarChip.Common.Models;
using Spectrometer.Interfaces;
using Spectrometer.Models;

namespace Spectrometer.Implements;

/// <summary>
/// 光谱仪基类
/// </summary>
public class SpectrometerBase : ISpectrometer
{
   public Task<bool> InitAsync(SpectrometerOptions options)
   {
      return Task.FromResult(true);
   }

   public Task<bool> GetOsaSourceData(uint dataLength, double[] osaWave, double[] osaPoData, ref string error)
   {
      return Task.FromResult(true);
   }

   public IAsyncEnumerable<OsaInfo> CalcOasData(IEnumerable<SimpleConditionItem> conditions)
   {
      throw new NotImplementedException();
   }


   public void Disconnect()
   {

   }
}