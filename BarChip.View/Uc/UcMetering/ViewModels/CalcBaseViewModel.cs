using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;
using System.Collections.ObjectModel;
using System.Windows.Data;
using HandyControl.Controls;
using HandyControl.Data;
using ViewModule.Enums;
using ViewModule.Models;
using ViewModule.Uc.UcMetering.Enums;
using ViewModule.Uc.UcMetering.Models;

namespace ViewModule.Uc.UcMetering.ViewModels;

public abstract partial class CalcBaseViewModel : BindableBase
{
    private FuncItem? _selectedFunc;
    private bool _popupExpanded;
    public ObservableCollection<FuncItem>? FuncItems { get; } = [];

    public ObservableCollection<AddFunItem>? AddFunItems { get; } = [];

    private ObservableCollection<ConditionBaseItem>? _conditionItems = [];

    public ObservableCollection<ConditionBaseItem>? ConditionItems
    {
        get => _conditionItems;
        set => SetProperty(ref _conditionItems, value);
    }

    /// <summary>
    /// 控件标题
    /// </summary>
    public string? Title { get; set; }

    /// <summary>
    /// 当前视图是何类型 
    /// </summary>
    public UcAddInfo? AddInfo { get; set; }

    /// <summary>
    /// 菜单是否展开
    /// </summary>
    public bool PopupExpanded
    {
        get => _popupExpanded;
        set => SetProperty(ref _popupExpanded, value);
    }

    /// <summary>
    /// 是否拥有算法
    /// </summary>
    public bool HasFunction => FuncItems?.Count > 0;
    /// <summary>
    /// 当前选中算法
    /// </summary>

    public FuncItem? Func
    {
        get => _selectedFunc;
        set => SetProperty(ref _selectedFunc, value);
    }

    /// <summary>
    /// 当前算法计算模式
    /// </summary>
    public FuncAddMode CalcMode
    {
        get
        {
            var tmp = ConditionItems?.ToList();
            if (true == tmp?.Exists(p => p.AddFunItem?.AddMode == FuncAddMode.SpecifiedPowerRange))
                return FuncAddMode.SpecifiedPowerRange;
            return FuncAddMode.SpecifiedCurRange;
        }
    }

    protected CalcBaseViewModel()
    {
        BindingOperations.EnableCollectionSynchronization(FuncItems, this);
        BindingOperations.EnableCollectionSynchronization(AddFunItems, this);
        BindingOperations.EnableCollectionSynchronization(ConditionItems, this);
    }

    /// <summary>
    /// 初始化界面固有参数
    /// </summary>
    /// <param name="funcItems"></param>
    /// <param name="addFunItems"></param>
    protected void InitializeOptions(IEnumerable<FuncItem>? funcItems, IEnumerable<AddFunItem>? addFunItems)
    {
        FuncItems?.Clear();
        AddFunItems?.Clear();

        foreach (var item in funcItems ?? [])
        {
            FuncItems?.Add(item);
        }

        foreach (var item in addFunItems ?? [])
        {
            AddFunItems?.Add(item);
        }

        Func = FuncItems?.FirstOrDefault();
    }

    /// <summary>
    /// 加载
    /// </summary>
    [RelayCommand]
    public virtual void Loaded()
    {

    }

    /// <summary>
    /// 创建单项
    /// </summary>
    /// <returns></returns>
    public abstract ConditionBaseItem GenerateItem(AddFunItem item);

    /// <summary>
    /// 添加子项
    /// </summary>
    /// <param name="item"></param>
    [RelayCommand]
    public virtual void AddSection(AddFunItem item)
    {
        var section = GenerateItem(item);
        ConditionItems ??= [];
        //保持同类型排序Index
        section.Index = ConditionItems!.Where(p => p.AddFunItem?.AddMode == item.AddMode).Count();
        ConditionItems?.Add(section);
        PopupExpanded = false;
    }

    [RelayCommand]
    private void DeleteItem(ConditionBaseItem item)
    {
        Growl.Ask(new GrowlInfo
        {
            Message = $"{(string.IsNullOrEmpty(item.Name) ? "确认删除该项?" : $"确认删除[{item.Name}]?")}",
            CancelStr = "否",
            ConfirmStr = "是",
            ActionBeforeClose = s =>
         {
             if (s)
             {
                 if (ConditionItems?.Contains(item) == true)
                     ConditionItems?.Remove(item);
             }
             return true;
         },
            Token = "Metering"
        });

    }
}
