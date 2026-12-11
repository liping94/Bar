using BarChip.Common.Models.Conditions;
using BarChip.Hardware.Abstractions;

namespace BarChip.Flow.Runtime;

/// <summary>总流程和工位流程从工位配置快照读取的共用参数。</summary>
public interface IStationRuntimeSettings : IStationHardwareBindings
{
    /// <summary>运行日志使用的工位名称。</summary>
    string StationName { get; }

    /// <summary>工位配置中的零基索引；未提供时返回 -1。</summary>
    int StationIndex => -1;

    /// <summary>工位前缀标识。</summary>
    string StationPrefix => "";

    /// <summary>工位的温控模式、目标温度和允许偏差。</summary>
    TemperatureCondition TemperatureCondition { get; }
}
