using AutoMapper;
using ViewModule.Conditions;
using ViewModule.Uc.UcMetering.ViewModels;

namespace ViewModule.Profiles;

public class MappingProfile : Profile
{
    public MappingProfile()
    {
        CreateMap<CalcBaseViewModel, ConditionItem>();
        CreateMap<ConditionItem, CalcBaseViewModel>();
    }
}