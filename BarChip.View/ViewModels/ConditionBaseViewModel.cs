using System.Collections.ObjectModel;
using BarChip.Core.Enums;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;
using Language;
using Prism.Mvvm;
using ViewModule.Conditions;
using ViewModule.Enums;
using ViewModule.Interfaces;
using ViewModule.Models;
using ViewModule.Uc.UcMetering.ViewModels;
using AppContext = ViewModule.Store.AppContext;

namespace ViewModule.ViewModels;

/// <summary>
/// 条件基类
/// </summary>
public abstract partial class ConditionBaseViewModel : BindableBase, IDataSave
{
    protected readonly AppContext Context;

    public virtual ObservableCollection<StationInfo>? StationInfos { get; } =
    [
        new StationInfo
            { StationMode = StationMode.Left, Description = LangService.Instance.GetValue("TcvLeftStation") },
        new StationInfo
            { StationMode = StationMode.Right, Description = LangService.Instance.GetValue("TcvRightStation") }
    ];

    /// <summary>
    /// 支持添加的控件类型
    /// </summary>
    public abstract ObservableCollection<UcAddInfo>? UcAddInfos { get; }

    /// <summary>
    /// 视图中的控件集合模型
    /// </summary>
    public ObservableCollection<CalcBaseViewModel>? UcItems
    {
        get;
        set => SetProperty(ref field, value);
    } = [];

    /// <summary>
    /// 是否显示工位切换
    /// </summary>
    public bool IsShowStations => StationInfos?.Count > 1;


    public StationInfo? SelectedStationInfo
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>
    /// Popup展示状态
    /// </summary>
    public bool PopupExpanded
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>
    /// 保存操作
    /// </summary>
    /// <returns></returns>
    public abstract Task<bool> SaveAsync();

    /// <summary>
    /// 初始化参数
    /// </summary>
    /// <returns></returns>
    public abstract Task<bool> InitParametersAsync();


    /// <summary>
    /// 左台或者右台参数信息
    /// </summary>
    public StationCondition? StationCondition { get; set; }


    protected ConditionBaseViewModel(AppContext context)
    {
        Context = context;
        SelectedStationInfo = StationInfos?.FirstOrDefault();
        _ = StationChangedAsync(SelectedStationInfo);
    }

    /// <summary>
    /// 工位切换变更
    /// </summary>
    /// <param name="stationInfo"></param>
    [RelayCommand]
    private async Task StationChangedAsync(StationInfo? stationInfo)
    {
        if (null == stationInfo)
            return;
        //切换时强制保存一次当前缓存信息到公共参数 避免参数切换未保存再切回失效
        await SaveAsync();
        SelectedStationInfo = stationInfo;
        StationCondition = stationInfo.StationMode == StationMode.Left
            ? Context.Condition!.Left
            : Context.Condition!.Right;
        await InitParametersAsync();
    }

    /// <summary>
    /// 添加对应的控件
    /// </summary>
    [RelayCommand]
    public abstract void AddControl(UcAddInfo? ucAddInfo);

    /// <summary>
    /// 删除控件
    /// </summary>
    /// <param name="vm"></param>
    [RelayCommand]
    public void DeleteControl(CalcBaseViewModel vm)
    {
        if (UcItems?.Contains(vm) == true)
        {
            Growl.Ask(new GrowlInfo
            {
                Message = $"确认删除单元[{vm.Title}]?",
                CancelStr = "取消",
                ConfirmStr = "确认", Token = "Metering",
                ActionBeforeClose =
                s =>
                {
                    if (s)
                        UcItems.Remove(vm);
                    return true;
                }
            });

        }
    }
}