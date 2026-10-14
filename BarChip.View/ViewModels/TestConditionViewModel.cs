using System.Collections.ObjectModel;
using BarChip.View.Models;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;
/// <summary>
/// LIV测试条件
/// </summary>
public partial class TestConditionViewModel(AppContext context) : ConditionBaseViewModel(context)
{
    public override ObservableCollection<UcAddInfo>? UcAddInfos { get; } = [];

    public override Task<bool> SaveAsync()
    {
       // throw new NotImplementedException();
        return Task.FromResult(true);
    }

    public override Task<bool> InitParametersAsync()
    {
        //throw new NotImplementedException();
        return Task.FromResult(true);
    }

    public override void AddControl(UcAddInfo? ucAddInfo)
    {
        throw new NotImplementedException();
    }
}