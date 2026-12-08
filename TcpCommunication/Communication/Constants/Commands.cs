namespace TcpCommunication.Communication.Constants;

public class Commands
{
   public const string SysScriptInfo = "SysScriptInfo";

   /// <summary>
   /// 同步链接状态
   /// </summary>
   public const string SysConnectingObject = "SysConnectingObject_M";

   /// <summary>
   /// 同步连接状态
   /// </summary>
   public const string SysGetStatus = "SysGetStatus_M";

   /// <summary>
   ///所有的测试型号
   /// </summary>
   public const string SysGetAllTestType = "SysGetAllTestType_M";
   /// <summary>
   /// 当前测试型号
   /// </summary>
   public const string SysGetTestType = "SysGetTestType_M";
   /// <summary>
   /// 设置当前测试型号
   /// </summary>
   public const string SysSetTestType = "SysSetTestType_M";
   /// <summary>
   /// 模式切换
   /// </summary>
   public const string SysSetAsHostMode = "SysSetAsHostMode_M";
   /// <summary>
   /// 设置运行状态
   /// </summary>
   public const string SysSetRunStatus = "SysSetRunStatus_M";
   /// <summary>
   ///复位
   /// </summary>
   public const string SysReset = "SysReset_M";
   /// <summary>
   ///运动系统自检
   /// </summary>
   public const string SelfCheck = "SelfCheck_M";
   /// <summary>
   ///控制温度
   /// </summary>
   public const string ControlTemp = "ControlTemp_M";
   /// <summary>
   ///读取温度
   /// </summary>
   public const string GetTempValue = "GetTempValue_M";
   /// <summary>
   ///读取温度
   /// </summary>
   public const string OpenFastWindow = "OpenFastWindow_M";
   /// <summary>
   /// Bar条上Chip移动动作
   /// </summary>
   public const string ChipMove = "ChipMove_M";
   /// <summary>
   /// 上料区域Bar识别有无
   /// </summary>
   public const string LoadAreaIdentify = "LoadAreaIdenttify_M";
   /// <summary>
   ///上料任务
   /// </summary>
   public const string LoadMaterialMove = "LoadMaterialMove_M";
   /// <summary>
   ///识别下一根bar
   /// </summary>
   public const string VisionNextBar = "VisionNextBar_M";
   /// <summary>
   ///识别下一颗Chip
   /// </summary>
   public const string VisionNextChip = "VisionNextChip_M";

   /// <summary>
   /// 开关光源
   /// </summary>
   public const string ChangeTestLight = "ChangeTestLight_M";

   ///<summary>
   /// 首颗chip定位及字符识别
   ///</summary>
   public const string FindFirstChip = "FindFirstChip_M";
   ///<summary>
   ///字符识别
   /// </summary>
   public const string GetOcrId = "GetOCRID_M";

   ///<summary>
   ///更新首颗位置
   /// </summary>
   public const string UpdateFirstChipDis = "UpdateFirstChipDis_M";

   /// <summary>
   ///探针运动
   /// </summary>
   public const string ProbeMove = "ProbeMove_M";
   /// <summary>
   ///工作台移载任务
   /// </summary>
   public const string TableTransferMove = "TableTransfeMove_M";
   /// <summary>
   ///功能测试移动任务
   /// </summary>
   public const string FunctionalTestMove = "FunctionalTestMove_M";
   /// <summary>
   ///下料任务
   /// </summary>
   public const string UnLoadMaterialMove = "UnLoadMaterialMove_M";
   /// <summary>
   ///三色灯控制
   /// </summary>
   public const string ControlLed = "ControlLed_M";
   /// <summary>
   ///	功能测试时,获取功率
   /// </summary>
   public const string PowerAtFunctionalTest = "PowerAtFunctionalTest_A";
   /// <summary>
   ///	开始功能测试
   /// </summary>
   public const string StartFunctionalTest = "StartFunctionalTest_M";


   /// <summary>
   ///	功能测试完成
   /// </summary>
   public const string EndFunctionalTest = "EndFunctionalTest_A";

   /// <summary>
   ///开始远场测试
   /// </summary>
   public const string StartDivTest = "StartDivTest_M";

   /// <summary>
   ///	获取温湿度值
   /// </summary>
   public const string GetHumitureValue = "GetHumitureValue_M";
   /// <summary>
   ///	单步测试时加电指令
   /// </summary>
   public const string PowerOnInstrution = "PowerOnInstrution_A";
   /// <summary>
   ///	远场测试时反馈给测试端PD旋转角度
   /// </summary>
   public const string DivPDAngle = "DivPDAngle_A";
}