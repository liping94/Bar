using Newtonsoft.Json;
using TcpCommunication.Communication.Enums;

namespace TcpCommunication.Communication.Models;

public record ResultData : ParamData
{
   [JsonProperty("ChipID")]
   public string[]? ChipIds { get; set; }
   [JsonProperty("Logic_ChipID")]
   public string[]? LogicalChipIds { get; set; }
   [JsonProperty("BarcodeID")]
   public string[]? BarCodeIds { get; set; }
   [JsonProperty("Logic_BarcodeID")]
   public string[]? LogicalBarCodeIds { get; set; }

   public string[]? CheckResult { get; set; }

   public string? ImgPath { get; set; }
   /// <summary>
   /// chip是否递增
   /// </summary>
   [JsonProperty("ChipIDAddFlag")]  
   public bool IsChipIdIncrease { get; set; }
   /// <summary>
   /// 继续测试类型
   /// </summary>
   public TestType TestFlag { get; set; }

   public bool NextChipExist { get; set; }
      
   /// <summary>  
   /// 实际常温TEC温度
   /// </summary>
   public Dictionary<TestStation, double>? Temperatures { get; set; }
}  