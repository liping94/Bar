using BarChip.Common.Enums;
using Newtonsoft.Json;
using System.Collections.ObjectModel;

namespace BarChip.Common.Models.Conditions;


public static class ConditionExtension
{

   /// <summary>
   /// 获取或创建测试条件。
   /// </summary>
   /// <param name="condition">测试条件。</param>
   /// <param name="type">类型。</param>
   /// <param name="title">标题。</param>
   /// <returns>与指定算法类型对应的计量条件。</returns>
   public static ConditionItem GetOrCreateCondition(this Condition condition, DataType type, string title)
   {
      var fd = condition.Items?.FirstOrDefault(p => p.Type == type);
      if (null != fd)
         return fd;
      var item = new ConditionItem
      {
         Title = title,
         Type = type,
      };
      (condition.Items ??= new()).Add(item);
      return item;
   }
}

/// <summary>
/// 计量点条件
/// </summary>
public class Condition : ObservableConfiguration
{
   /// <summary>
   /// 条目集合。
   /// </summary>
   [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
   public ObservableCollection<ConditionItem>? Items { get; set => SetProperty(ref field, value); } = new();

   /// <summary>读取已有类别，不为运行查询创建或修改配置。</summary>
   public ConditionItem? Find(DataType type) => Items?.FirstOrDefault(item => item.Type == type);
}


public class ConditionItem : ObservableConfiguration
{
   /// <summary>
   /// 标题。
   /// </summary>
   public string? Title
   {
      get;
      set => SetProperty(ref field, value);
   }

   /// <summary>
   /// 数据类型
   /// </summary>
   public DataType Type { get; set; }

   /// <summary>
   /// 条件项集合。
   /// </summary>
   [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
   public ObservableCollection<ConditionBaseItem> ConditionItems { get; set => SetProperty(ref field, value); } = new();

   /// <summary>
   /// 计量算法。
   /// </summary>
   public FuncItem? Func
   {
      get;
      set => SetProperty(ref field, value);
   }

   /// <summary>
   /// 计算模式
   /// </summary>
   [JsonIgnore]
   public FuncAddMode CalcMode
   {
      get
      {
         foreach (var addMode in Enum.GetValues<FuncAddMode>())
         {
            if (ConditionItems?.Any(p => p.AddFunItem?.AddMode == addMode) == true)
               return addMode;
         }

         return FuncAddMode.SpecifiedCur;
      }
   }
}
