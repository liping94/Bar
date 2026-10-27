using BarChip.Common.Models;
using Spectrometer.Interfaces;
using Spectrometer.Models;

namespace Spectrometer.Implements;

/// <summary>
/// 光谱仪基类
/// </summary>
public class SpectrometerBase : ISpectrometer
{
   /// <summary>
   /// 保留光谱仪初始化入口，当前返回成功但不建立设备连接。
   /// </summary>
   /// <param name="options">配置选项。</param>
   /// <returns>异步返回 true，仅作为占位结果。</returns>
   public Task<bool> InitAsync(SpectrometerOptions options)
   {
      return Task.FromResult(true);
   }

   /// <summary>
   /// 保留原始光谱读取入口，当前返回成功但不填充数据。
   /// </summary>
   /// <param name="dataLength">需要读取的数据长度。</param>
   /// <param name="osaWave">光谱波长数据。</param>
   /// <param name="osaPoData">光谱功率数据。</param>
   /// <param name="error">错误信息。</param>
   /// <returns>异步返回 true，仅作为占位结果。</returns>
   public Task<bool> GetOsaSourceData(uint dataLength, double[] osaWave, double[] osaPoData, ref string error)
   {
      return Task.FromResult(true);
   }

   /// <summary>
   /// 保留光谱结果计算入口，当前抛出未实现异常。
   /// </summary>
   /// <param name="conditions">测试条件集合。</param>
   /// <returns>预期为光谱测量点结果序列，当前尚未提供。</returns>
   public IAsyncEnumerable<OsaPoint> CalcOsaData(IEnumerable<SimpleConditionItem> conditions)
   {
      throw new NotImplementedException();
   }


   /// <summary>
   /// 保留光谱仪断开入口，当前不执行设备操作。
   /// </summary>
   public void Disconnect()
   {

   }
}