using Newtonsoft.Json;
using System.Collections.ObjectModel;
using BarChip.Common.Attributes;
using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.View.Models;
using BarChip.View.Uc.UcMetering.Enums;
using BarChip.View.Uc.UcMetering.Models;

namespace BarChip.View.Conditions;
/// <summary>
/// 计量点条件
/// </summary>
public class Condition
{
    public ObservableCollection<ConditionItem>? Items { get; set; }
}


public class ConditionItem
{
    public string? Title { get; set; }

    public UcAddInfo? AddInfo { get; set; }
  
    public ObservableCollection<ConditionBaseItem>? ConditionItems { get; set; }

    public FuncItem? Func { get; set; }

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
                if (ConditionItems?.ToList().Exists(p => p.AddFunItem.AddMode == addMode) == true)
                    return addMode;
            }

            return FuncAddMode.SpecifiedCur;
        }
    }
}