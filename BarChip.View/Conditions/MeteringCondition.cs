using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.View.Models;
using Newtonsoft.Json;
using Prism.Mvvm;
using System.Collections.ObjectModel;

namespace BarChip.View.Conditions;
/// <summary>
/// 计量点条件
/// </summary>
public class Condition
{
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<ConditionItem>? Items { get; set; }
}


public class ConditionItem : BindableBase
{
   public string? Title
   {
      get;
      set => SetProperty(ref field, value);
   }

   public UcAddInfo? AddInfo { get; set; }

    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public ObservableCollection<ConditionBaseItem> ConditionItems { get; set; } = new();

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
