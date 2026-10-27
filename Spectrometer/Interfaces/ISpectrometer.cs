using BarChip.Common.Models;
using Spectrometer.Models;

namespace Spectrometer.Interfaces;

public interface ISpectrometer
{
   /// <summary>
   /// 初始化光谱仪
   /// </summary>
   /// <param name="options">配置选项。</param>
   /// <returns>初始化光谱仪是否成功。</returns>
   Task<bool> InitAsync(SpectrometerOptions options);

   /// <summary>
   /// 获取光谱仪原始数据
   /// </summary>
   /// <param name="dataLength">数据长度</param>
   /// <param name="osaWave">波长数组</param>
   /// <param name="osaPoData">功率数组</param>
   /// <param name="error">错误信息</param>
   /// <returns>获取光谱仪原始数据是否成功。</returns>
   Task<bool> GetOsaSourceData(uint dataLength, double[] osaWave, double[] osaPoData,ref string error);

   /// <summary>
   /// 根据计量点条件进行光谱测试
   /// </summary>
   /// <param name="conditions">测试条件集合。</param>
   /// <returns>光谱测量点结果集合。</returns>

   IAsyncEnumerable<OsaPoint> CalcOsaData(IEnumerable<SimpleConditionItem> conditions);

   /// <summary>
   /// 断开连接
   /// </summary>
   void Disconnect();
   
}