namespace BarChip.Common.Models.Conditions;

public enum DataType
{
   /// <summary>
   /// 阈值
   /// </summary>
   Ith,
   /// <summary>
   /// 等效电阻
   /// </summary>
   Rs,
   /// <summary>
   /// 电流计算
   /// </summary>
   Io,
   /// <summary>
   /// 光谱点条件
   /// </summary>
   Osa,
   /// <summary>
   /// 电压计算
   /// </summary>
   Vf,
   /// <summary>
   /// 斜效率
   /// </summary>
   Se,
   /// <summary>
   /// 前光Kink计算
   /// </summary>
   PoKink,
   /// <summary>
   /// 背光Kink计算
   /// </summary>
   BpoKink,
   /// <summary>
   /// 前光功率计算
   /// </summary>
   Po,
   /// <summary>
   /// 背光功率计算
   /// </summary>
   Bpo,
   /// <summary>
   /// RS_TD 测量点
   /// </summary>
   RsTd,
   /// <summary>
   /// 前背光比测量点
   /// </summary>
   PoBpoPer,
   /// <summary>
   /// WPE 测量点
   /// </summary>
   Wpe
}
