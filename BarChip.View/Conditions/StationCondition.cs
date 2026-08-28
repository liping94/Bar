using BarChip.Core;
using Newtonsoft.Json;
using Prism.Mvvm;


namespace ViewModule.Conditions;

public class ConditionBase : BindableBase
{
   /// <summary>
   /// 参数分档规格条件
   /// </summary>
   public Classification? Classification { get; set; } = new();

   /// <summary>
   /// 合格参数条件
   /// </summary>
   public Qualification? Qualification { get; set; } = new();
}

public class ProcessCondition
{
   /// <summary>
   /// 工位参数集合 使用ObjectCreationHandling.Replace特性，当反序列化时，替换掉默认构造中添加的工位信息
   /// </summary>
   [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
   public List<StationCondition>? StationConditions { get; set; } = new();

   public ProcessCondition()
   {
      StationConditions?.Clear();
      for (var i = 0; i < WorkStation.WorkStationCount; i++)
      {
         StationConditions?.Add(new StationCondition());
      }
   }

   /// <summary>
   /// 获取指定的条件对象
   /// </summary>
   /// <param name="index"></param>
   /// <returns></returns>
   private StationCondition? GetView(int index = 0)
   {
      if (index < 0 || index > StationConditions.Count)
         return null;
      return StationConditions[index];
   }
   /// <summary>
   /// 左台测试条件
   /// </summary>
   [JsonIgnore]
   public StationCondition? Left => GetView();
   /// <summary>
   /// 右台测试条件
   /// </summary>
   [JsonIgnore]
   public StationCondition? Right => GetView(1);
}

public class StationCondition
{
   /// <summary>
   /// 计量点条件
   /// </summary>
   public Condition? MeteringCondition { get; set; } = new();

   /// <summary>
   /// 光谱测试条件  
   /// </summary>
   public SpectralCondition? SpectralCondition { get; set; } = new();

   /// <summary>
   /// Liv测试条件
   /// </summary>
   public LivCondition? LivCondition { get; set; } = new();

   /// <summary>
   /// Ea测试条件
   /// </summary>
   public EaCondition? EaCondition { get; set; } = new();
}