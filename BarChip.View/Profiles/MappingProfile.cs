using AutoMapper;
using BarChip.View.Models;

namespace BarChip.View.Profiles;

public class MappingProfile : Profile
{
    public MappingProfile()
    {
        CreateMap<StationInfo, StationInfoBase>();
        CreateMap<StationInfoBase, StationInfo>(MemberList.Source);
    }
}
