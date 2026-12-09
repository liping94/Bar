namespace Spectrometer.Enums;

/// <summary>SDK 内置支持的光谱仪系列型号。</summary>
public enum SpectrometerModel
{
    /// <summary>Yokogawa AQ6360 / AQ6370 / B / C / D / E 系列光谱仪。</summary>
    Aq6370,
    /// <summary>CY6362D 光谱仪。</summary>
    Cy6362D,
    /// <summary>德力 AE8X / AE8500 / AE8600 系列光谱仪。</summary>
    Ae8600,
    /// <summary>Anritsu MS9740 / A / B 系列光谱仪。</summary>
    Ms9740
}

/// <summary>光谱仪对轨迹执行的激光器光谱分析模式。</summary>
public enum SpectrumAnalysisMode
{
    /// <summary>分布反馈激光器分析，可返回边模抑制比等指标。</summary>
    Dfb,
    /// <summary>法布里–珀罗激光器分析，可返回模式数等指标。</summary>
    FabryPerot
}

/// <summary>仪器换算波长时使用的介质基准。</summary>
public enum SpectrumMedium
{
    /// <summary>空气波长。</summary>
    Air,
    /// <summary>真空波长。</summary>
    Vacuum
}

/// <summary>AQ6370、CY6362D、AE8600 驱动使用的灵敏度档位。</summary>
public enum SpectrumSensitivity
{
    /// <summary>普通保持档，对应设备命令 NHLD。</summary>
    NormalHold,
    /// <summary>普通自动档，对应设备命令 NAUT。</summary>
    NormalAuto,
    /// <summary>中灵敏度档，对应设备命令 MID。</summary>
    Mid,
    /// <summary>高灵敏度 1 档。</summary>
    High1,
    /// <summary>高灵敏度 2 档。</summary>
    High2,
    /// <summary>高灵敏度 3 档。</summary>
    High3,
    /// <summary>设备命令 NORMAL 对应的普通灵敏度档。</summary>
    Normal
}

/// <summary>支持调速的光谱仪使用的扫描速度档位。</summary>
public enum SpectrumSweepSpeed
{
    /// <summary>标准速度（1x）。</summary>
    Normal,
    /// <summary>双倍速度档（2x）。</summary>
    Double
}
