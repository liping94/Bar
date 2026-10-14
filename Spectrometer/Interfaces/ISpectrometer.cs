using BarChip.Common.Models;
using Spectrometer.Models;

namespace Spectrometer.Interfaces;

public interface ISpectrometer
{
   /// <summary>
   /// 初始化光谱仪
   /// </summary>
   /// <returns></returns>
   Task<bool> InitAsync(SpectrometerOptions options);

   /// <summary>
   /// 获取光谱仪原始数据
   /// </summary>
   /// <param name="dataLength">数据长度</param>
   /// <param name="osaWave">波长数组</param>
   /// <param name="osaPoData">功率数组</param>
   /// <param name="error">错误信息</param>
   /// <returns></returns>
   Task<bool> GetOsaSourceData(uint dataLength, double[] osaWave, double[] osaPoData,ref string error);

   /// <summary>
   /// 根据计量点条件进行光谱测试
   /// </summary>
   /// <param name="conditions"></param>
   /// <returns></returns>

   IAsyncEnumerable<OsaInfo> CalcOasData(IEnumerable<SimpleConditionItem> conditions);

   /// <summary>
   /// 断开连接
   /// </summary>
   void Disconnect();
   
}