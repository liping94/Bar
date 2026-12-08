namespace Instrument.Interfaces;

/// <summary>物理通道身份。驱动通过能力接口公开已接入的操作。</summary>
public interface ISmuChannel
{
    /// <summary>仪器的物理通道序号，从 1 开始。</summary>
    int PhysicalNumber { get; }
    string Name { get; }
}
