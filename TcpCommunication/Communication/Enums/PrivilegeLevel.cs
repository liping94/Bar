using System.ComponentModel;

namespace TcpCommunication.Communication.Enums;

public enum PrivilegeLevel
{
   /// <summary>
   /// 开发者权限
   /// </summary>
   Coder,
   /// <summary>
   /// 管理员权限
   /// </summary>
   Admin,
   /// <summary>
   /// 操作员权限
   /// </summary>
   Operator
}

public enum ProbePlus
{
   /// <summary>
   /// 探针静态位
   /// </summary>
   ProbeStatic,
   /// <summary>
   /// 探针测试位
   /// </summary>
   ProbeTest,
   /// <summary>
   /// 探针安全位置
   /// </summary>
   ProbeSafe,
   /// <summary>
   /// 探针打点位置
   /// </summary>
   ProbePoint
}

/// <summary>
/// 字符识别模式
/// </summary>
public enum CharMode
{
   /// <summary>
   /// 手动识别定位
   /// </summary>
   MunalVision,

   /// <summary>
   /// 自动识别核对
   /// </summary>
   CheckVision,

   /// <summary>
   /// 自动识别定位不核对
   /// </summary>
   AutoVision
}

/// <summary>
/// 测试项目
/// </summary>
public enum CouplePos
{
   /// <summary>
   /// 积分球
   /// </summary>
   [Description("PD")]
   PosLiv,
   /// <summary>
   /// 光谱
   /// </summary>
   [Description("光谱")]
   PosOsa,
   /// <summary>
   /// 远场测试
   /// </summary>
   [Description("发散角测试")]
   FFTest,
}

/// <summary>
/// 三色灯
/// </summary>
public enum LedStatus
{
   /// <summary>
   /// 红灯
   /// </summary>
   Led_Red = 0,
   /// <summary>
   /// 绿灯
   /// </summary>
   Led_Green,
   /// <summary>
   /// 黄灯
   /// </summary>
   Led_Yellow,
   /// <summary>
   /// 蜂鸣器
   /// </summary>
   Led_Buzzer,
   /// <summary>
   /// 关闭所有
   /// </summary>
   OutTurnOff
}

/// <summary>
/// 运行状态控制
/// </summary>
public enum EnumSysRun
{
   /// <summary>
   /// 停止
   /// </summary>
   [Description("Stop")]
   Stop,
   /// <summary>
   /// 开始
   /// </summary>
   [Description("Start")]
   Start,
   /// <summary>
   /// 暂停
   /// </summary>
   [Description("Pasue")]
   Pasue,
   /// <summary>
   /// 继续
   /// </summary>
   [Description("Continue")]
   Continue
}

/// <summary>
///温控
/// </summary>
public enum TempWorkModel
{
   /// <summary>
   /// 打开
   /// </summary>
   Open = 0,
   /// <summary>
   /// 关闭
   /// </summary>
   Close,
   /// <summary>
   /// 自整定
   /// </summary>
   AutoTuning
}

/// <summary>
/// 连接对象
/// </summary>
public enum ConObjectModel
{
   /// <summary>
   /// 测试端
   /// </summary>
   App = 1,
   /// <summary>
   /// 视觉端
   /// </summary>
   Vision
}

public enum TestType
{
   /// <summary>
   /// 测试停止
   /// </summary>
   TestStop,
   /// <summary>
   /// 测试继续
   /// </summary>
   Continue,
   /// <summary>
   /// 重新上料-同一孔位
   /// </summary>
   ReLoadBar_Same,
   /// <summary>
   /// 下一孔位
   /// </summary>
   ReLoadBar_Next,
   /// <summary>
   /// 停止循环
   /// </summary>
   StopCycle,
   /// <summary>
   /// 重新下料
   /// </summary>
   ReUnLoad
}

/// <summary>
/// 工位
/// </summary>
public enum TestStation
{
  Station1,
  Station2,
  Station3
}