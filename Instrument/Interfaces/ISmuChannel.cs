using Instrument.Models;

namespace Instrument.Interfaces;

/// <summary>直流、脉冲、单点与扫描使用同一通道，通过配置选择模式。</summary>
public interface ISmuChannel
{
    string Name { get; }
    SmuRunState State { get; }
    /// <summary>仅成功执行关闭指令或确认有限扫描正常结束后为 true。</summary>
    bool IsOutputOffConfirmed { get; }
    void Configure(SmuConfiguration configuration);
    void Start();
    SmuResult ReadResult(CancellationToken cancellationToken = default);
    void Stop();
}
