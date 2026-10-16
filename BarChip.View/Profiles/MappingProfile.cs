using AutoMapper;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.Uc.UcMetering.ViewModels;

namespace BarChip.View.Profiles;

public class MappingProfile : Profile
{
    public MappingProfile()
    {
        CreateMap<CalcBaseViewModel, ConditionItem>();
        CreateMap<ConditionItem, CalcBaseViewModel>();
        CreateMap<StationInfo, StationInfoBase>();
        CreateMap<StationInfoBase, StationInfo>(MemberList.Source);
    }
}