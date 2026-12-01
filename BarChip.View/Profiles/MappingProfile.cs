using AutoMapper;
using BarChip.View.Models;

namespace BarChip.View.Profiles;

public class MappingProfile : Profile
{
    /// <summary>
    /// 初始化 MappingProfile 实例。
    /// </summary>
    public MappingProfile()
    {
        CreateMap<StationInfo, StationInfoBase>()
            .ForMember(d => d.DeviceBindings, o => o.Ignore())
            .ForMember(d => d.SourceAssignments, o => o.Ignore())
            .AfterMap((s, d) =>
            {
                d.DeviceBindings = s.DeviceBindings.ToList();
                d.SourceAssignments = s.SourceAssignments.ToList();
            });
        CreateMap<StationInfoBase, StationInfo>()
            .ForMember(d => d.DeviceBindings, o => o.Ignore())
            .ForMember(d => d.SourceAssignments, o => o.Ignore())
            .AfterMap((s, d) =>
            {
                d.DeviceBindings = s.DeviceBindings.ToList();
                d.SourceAssignments = s.SourceAssignments.ToList();
            });
    }
}
