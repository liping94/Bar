namespace Instrument.Models;

public class DirectCurOutPulseOption
{
    public double DcCurVal { get; set; }

    public double VoltageLimit { get; set; }

    public double PulseWidth { get; set; }

    public double PulsePeriod { get; set; }

    public double Nplc { get; set; } = 0.002d;

    public bool PulseMode { get; set; } = false;

    public List<int> TriggerOff { get; set; } = [];

    public List<int> TriggerOut { get; set; } = [];

    public int SourceTimerIndex { get; set; }

    public int MeasureTimerIndex { get; set; }
    
    public int EndPulseTimerIndex { get; set; }
}