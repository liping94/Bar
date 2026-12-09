namespace BarChip.Hardware.Core.Interfaces;

/// <summary>仪器连接配置基类。具体配置类型决定如何创建通信对象。</summary>
public abstract class InstrumentOption
{
    /// <summary>通信超时，单位 ms。</summary>
    public int Timeout { get; init; } = 3000;

    /// <summary>连接超时，单位 ms；未设置时使用 Timeout。</summary>
    public int? ConnectTimeout { get; init; }

    /// <summary>此配置对应的实际连接接口，用于校验型号能力。</summary>
    public abstract InstrumentConnectionMode ConnectionMode { get; }

    /// <summary>指示驱动在重连时是否允许重建底层通信对象；外部借用会话应返回 false。</summary>
    public virtual bool CanRecreateCommunication => true;

    /// <summary>
    /// 创建未打开的通信对象。派生配置可以为运行时提供已打开会话的借用适配器。
    /// </summary>
    protected internal abstract ICommunication CreateCommunication();
}
