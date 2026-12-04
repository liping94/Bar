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
}