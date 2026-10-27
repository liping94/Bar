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
            .ForMember(d => d.SourceMeterId, o => o.Ignore())
            .ForMember(d => d.SpectrometerId, o => o.Ignore())
            .ForMember(d => d.MotionControllerId, o => o.Ignore())
            .ForMember(d => d.DeviceBindings, o => o.Ignore())
            .AfterMap((s, d) => d.DeviceBindings = s.DeviceBindings.ToList());
        CreateMap<StationInfoBase, StationInfo>()
            .ForMember(d => d.SourceMeterId, o => o.Ignore())
            .ForMember(d => d.SpectrometerId, o => o.Ignore())
            .ForMember(d => d.MotionControllerId, o => o.Ignore())
            .ForMember(d => d.DeviceBindings, o => o.Ignore())
            .AfterMap((s, d) => d.DeviceBindings = s.DeviceBindings.ToList());
    }
}
