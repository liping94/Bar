using BarChip.Common.Models;
using Newtonsoft.Json;

namespace BarChip.View.Conditions;

public enum CalibrationMode { Continuous, Pulse }
public enum CalibrationCoupling { IntegratingSphere, Pd }

/// <summary>Per-station calibration stored with the test model. Readings are never simulated.</summary>
public sealed class CalibrationCondition
{
    public double FrontCoefficient { get; set; } = 1;
    public double BackCoefficient { get; set; } = 1;
    public double VoltageCoefficient { get; set; } = 1;
    public double ThresholdOffset { get; set; }
    public double ResistanceOffset { get; set; }
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public Dictionary<Guid, double> WavelengthOffsets { get; set; } = new();

    // Read the previous fixed slots once; all new values use stable spectral point IDs.
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public Dictionary<int, double>? LegacyWavelengthOffsets { get; set; }
    [JsonProperty("Wavelength1")] private double Legacy1 { set => Legacy(0, value); }
    [JsonProperty("Wavelength2")] private double Legacy2 { set => Legacy(1, value); }
    [JsonProperty("Wavelength3")] private double Legacy3 { set => Legacy(2, value); }
    [JsonProperty("Wavelength4")] private double Legacy4 { set => Legacy(3, value); }
    [JsonProperty("Wavelength5")] private double Legacy5 { set => Legacy(4, value); }
    private void Legacy(int index, double value) => (LegacyWavelengthOffsets ??= new())[index] = value;
    public CalibrationMode Mode { get; set; }
    public CalibrationCoupling Coupling { get; set; }
    public double Current { get; set; }
    public double ContinuousPeriod { get; set; } = 2000;
    public double BufferTime { get; set; } = 10;
    public double PulseWidth { get; set; } = 20;
    public double PulsePeriod { get; set; } = 200;
    public double SamplingDelay { get; set; } = 1200;
    public double IntegrationTime { get; set; } = 600;
    public double? FrontMeasured { get; set; }
    public double? FrontStandard { get; set; }
    public double? BackMeasured { get; set; }
    public double? BackStandard { get; set; }
    public double? VoltageMeasured { get; set; }
    public double? VoltageStandard { get; set; }
    public DateTimeOffset? SavedAt { get; set; }
    public void NormalizeWavelengthOffsets(IReadOnlyList<ConditionBaseItem> points)
    {
        WavelengthOffsets ??= new();
        var ids = points.Select(p => p.PointId).ToHashSet();
        foreach (var stale in WavelengthOffsets.Keys.Where(id => !ids.Contains(id)).ToArray()) WavelengthOffsets.Remove(stale);
        for (var i = 0; i < points.Count; i++)
            WavelengthOffsets.TryAdd(points[i].PointId, LegacyWavelengthOffsets?.GetValueOrDefault(i) ?? 0);
        if (points.Count > 0) LegacyWavelengthOffsets = null;
    }
    public CalibrationCondition Clone()
    {
        var clone = (CalibrationCondition)MemberwiseClone();
        clone.WavelengthOffsets = new(WavelengthOffsets ?? new());
        clone.LegacyWavelengthOffsets = LegacyWavelengthOffsets is null ? null : new(LegacyWavelengthOffsets);
        return clone;
    }
}
