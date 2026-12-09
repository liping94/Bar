namespace Instrument.Interfaces;

/// <summary>源表物理通道的基础身份契约。具体源测能力通过 <see cref="IDcSourceChannel"/>、<see cref="ISmuSweepChannel"/> 等能力接口公开。</summary>
public interface ISmuChannel
{
    /// <summary>仪器的物理通道序号，从 1 开始。</summary>
    int PhysicalNumber { get; }

    /// <summary>通道的逻辑名称（例如 Keithley 2600B 的 <c>a</c>/<c>b</c>，PSS 1304X 的 <c>1</c>~<c>4</c>）。</summary>
    string Name { get; }
}
