using BarChip.Common.Extensions;
using System.Collections.ObjectModel;
using AutoMapper;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Models;
using BarChip.View.Uc.UcMetering.ViewModels;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>
/// 计量点条件
/// </summary>
public partial class MeteringConditionViewModel(AppContext context,IMapper mapper) : ConditionBaseViewModel(context)
{
    public override ObservableCollection<UcAddInfo>? UcAddInfos { get; } = [
      new UcAddInfo{Title = "Ith",Type = CtrlType.Ith},
      new UcAddInfo{Title = "PoBpo",Type = CtrlType.PoBpo},
      new UcAddInfo{Title = "Rs",Type = CtrlType.Rs},
      new UcAddInfo{Title = "Iop",Type = CtrlType.Iop},
    ];

    public override Task<bool> SaveAsync()
    {
        var condition = new Condition { Items = [] };
        
        foreach (var ucAdd in UcItems ?? [])
        {
            var item = mapper.Map<ConditionItem>(ucAdd);
            condition.Items.Add(item);
        }

        StationCondition?.MeteringCondition = condition;
        return Task.FromResult(true);
    }

    public override Task<bool> InitParametersAsync()
    {
        UcItems?.Clear();
        if (null != StationCondition?.MeteringCondition && StationCondition?.MeteringCondition?.Items?.Any() == true)
        {
            foreach (var item in StationCondition.MeteringCondition.Items)
            {
                CalcBaseViewModel vm = item.AddInfo switch
                {
                    { Type: CtrlType.Iop } => new IoMeteringViewModel(),
                    _ => new IthMeteringViewModel()
                };

                mapper.Map(item, vm);
                //针对ItemsControl类似的反向选中 需要在控件的数据源中匹配对应的值，这样View中才会被选中，因为是序列化，值相同但是地址不同
                vm.Func = vm.FuncItems?.FirstOrDefault(p => p.FuncMode == item.Func?.FuncMode) ?? vm.FuncItems?.FirstOrDefault();
                UcItems?.Add(vm);
            }

        }


        return Task.FromResult(true);
    }

    public override void AddControl(UcAddInfo? ucAddInfo)
    {
        if (null == ucAddInfo)
            return;
        UcItems ??= [];
        CalcBaseViewModel info = ucAddInfo switch
        {
            { Type: CtrlType.Iop } => new IoMeteringViewModel { Title = "" },
            _ => new IthMeteringViewModel { Title = "Ith计算", AddInfo = ucAddInfo }
        };

        UcItems?.Add(info);
        PopupExpanded = false;
    }
}