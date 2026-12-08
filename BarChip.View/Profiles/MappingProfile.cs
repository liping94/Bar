using AutoMapper;
using BarChip.View.Models;
using BarChip.Common.Models.Conditions;
using BarChip.PermissionControl.Models;
using BarChip.View.ViewModels.Operation;

namespace BarChip.View.Profiles;

public class MappingProfile : Profile
{
    /// <summary>
    /// 初始化 MappingProfile 实例。
    /// </summary>
    public MappingProfile()
    {
        CreateStationMap<StationInfoBase, StationInfoBase>();
        CreateStationMap<StationInfo, StationInfoBase>();
        CreateStationMap<StationInfoBase, StationInfo>();

        // 同类型编辑草稿按约定复制全部属性，新增字段无需维护逐项赋值。
        CreateMap<SpectralPointCondition, SpectralPointCondition>();
        CreateMap<UserAccount, UserAccount>();

        CreateMap<OperationChartViewModel, OperationChartViewModel>()
            .ConstructUsing(s => new(s.Key, s.Title, s.Subtitle, s.XLabel, s.YLabel))
            .ForMember(d => d.Viewport, o => o.Ignore())
            .ForMember(d => d.Series, o => o.Ignore())
            .ForMember(d => d.OverlapTraces, o => o.Ignore())
            .ForMember(d => d.ConfigurationSnapshot, o => o.MapFrom(s => s.ConfigurationSnapshot == null ? null : s.ConfigurationSnapshot.Snapshot()))
            .ForMember(d => d.HistoricalConfiguration, o => o.MapFrom(s => s.HistoricalConfiguration == null ? null : s.HistoricalConfiguration.Snapshot()))
            .AfterMap((s, d) =>
            {
                // 采集曲线按原约定共享，配置独立复制，视口由新图表自行维护。
                d.Series = s.Series;
                d.OverlapTraces = s.OverlapTraces;
            });
    }

    private void CreateStationMap<TSource, TDestination>()
        where TSource : StationInfoBase
        where TDestination : StationInfoBase
    {
        CreateMap<TSource, TDestination>()
            .ForMember(d => d.DeviceBindings, o => o.Ignore())
            .ForMember(d => d.SourceAssignments, o => o.Ignore())
            .AfterMap((s, d) =>
            {
                // AutoMapper 默认复用目标集合；重新赋值才能触发工位属性通知。
                // 列表元素是不可变记录，只需复制列表本身。
                d.DeviceBindings = s.DeviceBindings.ToList();
                d.SourceAssignments = s.SourceAssignments.ToList();
            });
    }
}
