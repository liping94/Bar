using Newtonsoft.Json;
using TcpCommunication.Communication.Enums;

namespace TcpCommunication.Communication.Models;

public record ParamData()
{
   /// <summary>
   /// 工位
   /// </summary>
   public int? Station { get; set; } = 0;

   /// <summary>
   /// 测试型号
   /// </summary>
   public string? TypeName { get; set; }

   /// <summary>
   /// 设备运行状态
   /// </summary>
   public string? StatusCode { get; set; }

   /// <summary>
   /// 器件位置 0:积分球、1:光谱、2:焦距收光、3:远场测试 4.近场测试
   /// </summary>
   public int CouplePos { get; set; }

   /// <summary>
   /// 料盒号
   /// </summary>
   public int BoxNum { get; set; } = 1;
   /// <summary>
   /// 下料方式
   /// </summary>
   public int UnLoadWay { get; set; }

   /// <summary>
   /// Bar孔位
   /// </summary>
   [JsonProperty("MerialNum")]
   public int HoleNo { get; set; }
   /// <summary>
   /// 下料是否存图
   /// </summary>
   public bool SavePic { get; set; }

   /// <summary>
   /// 模块名
   /// </summary>
   public string? ModuleScriptName { get; set; }

   /// <summary>
   /// 芯片坐标
   /// </summary>
   public int ChipLocation { get; set; }

   /// <summary>
   /// 当前使用脚本名称
   /// </summary>
   public string? UseScriptName { get; set; }

   /// <summary>
   /// 启用调试模式
   /// </summary>
   public bool IsAsHostMode { get; set; }

   /// <summary>
   /// 设定功率
   /// </summary>
   public double SetPower { get; set; }

   /// <summary>
   /// 实际功率
   /// </summary>
   public double ActualPower { get; set; }

   /// <summary>  
   /// 是否寻找功率最大值,若是，则设定功率无效
   /// </summary> 
   public bool MaxiNunFlag { get; set; }

   public ProbePlus ProbePlus { get; set; }

   /// <summary>
   ///目标温度
   /// </summary>
   public double TargetTemp { get; set; }

   /// <summary>
   /// 温度补偿
   /// </summary>
   public double TargetTempOffset { get; set; }

   /// <summary>
   ///温控打开或者关闭：0 打开，1 关闭，2 自整定
   /// </summary>
   public uint WorkMode { get; set; }

   /// <summary>
   /// 是否自动识别
   /// </summary>
   public int CharMode { get; set; }

   /// <summary>
   /// 移动方向  0：正方向 1.负方向
   /// </summary>
   public int MoveDirection { get; set; }

   /// <summary>
   /// 移动Chip间隔个数
   /// </summary>
   public int ChipMoveNumber { get; set; }

   /// <summary>
   /// Ng打点位移距离
   /// </summary>
   public double NgPointMoveDis { get; set; }

   /// <summary>
   /// 焦距耦合时候的类型  false :常规耦合 true :精密耦合
   /// </summary>
   public bool FocusCoupleFlag { get; set; }

   /// <summary>
   ///加电模块 Z轴 抬起还是压下
   /// </summary>
   public bool ClampFlag { get; set; }

   /// <summary>
   /// 三色灯类型
   /// </summary>
   public int LedType { get; set; }

   /// <summary>
   ///chip规格尺寸（腔长）
   /// </summary>
   public int ChipTypeLength { get; set; } = 1000;

   /// <summary>
   ///chip宽度
   /// </summary>
   public int ChipTypeWide { get; set; } = 200;

   /// <summary>
   ///chip厚度
   /// </summary>
   public int ChipTypeHeight { get; set; } = 20;

   /// <summary>
   ///首颗Chip像素位置
   /// </summary>
   public int FirstChipPixel { get; set; } = 3072 / 2;//2680;

   /// <summary>
   /// 重复测试模式 0：单次测试   1：重复测试  （重复测试时，第二次及后续均直接移动至第一次开始测试位置）
   /// </summary>
   public int RepeatMode = 0;
   /// <summary>
   /// 弹窗提示
   /// </summary>
   public string Tips = "";
   /// <summary>
   /// 当前偏振片旋转角度
   /// </summary>
   public double PolaroidAngleNow { get; set; }
   /// <summary>
   /// 偏振片需要旋转角度
   /// </summary>
   public double PolaroidMoveAngle { get; set; }
   /// <summary>
   /// 偏振片 1输入端2输出端
   /// </summary>
   public int PolaroidStation { get; set; }

   [JsonProperty("OCR_Count")]
   public int? OcrCount { get; set; }

}