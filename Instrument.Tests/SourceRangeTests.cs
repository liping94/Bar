using System.Globalization;
using Instrument.Metadata;
using Instrument.Models;
using Instrument.Units;

namespace Instrument.Tests;

internal static class SourceRangeTests
{
    public static void UnitsAndCatalog()
    {
        static void Check(bool success,string message){if(!success)throw new InvalidOperationException(message);}
        static void Reject<T>(Action action) where T:Exception{try{action();}catch(T){return;}throw new InvalidOperationException($"Expected {typeof(T).Name}.");}
        Check(new PhysicalValue(1000m,UnitId.Milliampere).In(UnitId.Ampere).Value==1m,"mA → A");
        Check(new PhysicalValue(100m,UnitId.Microampere).In(UnitId.Milliampere).Value==.1m,"μA → mA");
        Check(new PhysicalValue(.1m,UnitId.Microampere).BaseValue==.0000001m,"decimal small ranges");
        Check(new PhysicalValue(1000m,UnitId.Millivolt).In(UnitId.Volt).Value==1m,"mV → V");
        Check(new PhysicalValue(1m,UnitId.Milliwatt).In(UnitId.Watt).Value==.001m,"mW → W");
        foreach(var alias in new[]{"uA","μA","µA"})Check(UnitCatalog.Parse(alias).Id==UnitId.Microampere,"micro aliases");
        Reject<ArgumentException>(()=>UnitCatalog.Parse("MA"));
        Reject<ArgumentException>(()=>UnitCatalog.Parse("unknown"));
        Reject<InvalidOperationException>(()=>new PhysicalValue(1m,UnitId.Milliampere).In(UnitId.Watt));
        Reject<ArgumentException>(()=>UnitCatalog.ParseValue(1m,"W",SourceRangeRoles.Get(SourceRangeRole.Power).Quantity));
        Reject<OverflowException>(()=>new PhysicalValue(decimal.MaxValue,UnitId.Ampere).In(UnitId.Microampere));
        Reject<OverflowException>(()=>new PhysicalValue(.0000000000000000000000000001m,UnitId.Microampere).In(UnitId.Ampere));
        Check(UnitCatalog.ParseNumber("1e-6",CultureInfo.InvariantCulture)==.000001m,"scientific decimal input");
        Check(UnitCatalog.ParseNumber("1,25",CultureInfo.GetCultureInfo("de-DE"))==1.25m,"local decimal separator");
        Reject<OverflowException>(()=>UnitCatalog.ParseNumber("1.00000000000000000000000000001",CultureInfo.InvariantCulture));
        Reject<OverflowException>(()=>UnitCatalog.ParseNumber("1e-29",CultureInfo.InvariantCulture));
        var culture=CultureInfo.CurrentCulture;
        try{CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("de-DE");Check(UnitCatalog.ProtocolNumber(new(1.5m,UnitId.Milliampere),UnitId.Ampere)=="0.0015","protocol culture");}
        finally{CultureInfo.CurrentCulture=culture;}
        var profile=new SourceRangeProfile{ModelId="pss.13043",Entries=new()
        {
            new(){Id="one",Role=SourceRangeRole.Current,Value=1000m,UnitCode="mA",ProtocolKey="I_1",IsDefault=true},
            new(){Id="two",Role=SourceRangeRole.Current,Value=1m,UnitCode="A",ProtocolKey="I_2"}
        }};
        Check(profile.Validate().Contains("等值重复"),"equivalent range duplicate");
        profile.Entries.RemoveAt(1);Check(profile.Validate()=="","valid profile");
        profile.Entries[0]=profile.Entries[0] with{ProtocolKey=""};
        profile.Entries.Add(new(){Id="pending-two",Role=SourceRangeRole.Current,Value=2m,UnitCode="A"});
        Check(profile.Validate()=="","pending ranges may omit unknown protocol keys");
        profile.Entries.RemoveAt(1);
        profile.Entries[0]=profile.Entries[0] with{Enabled=false};Check(profile.Validate().Contains("默认档必须启用"),"disabled default");
        var catalog=InstrumentModelCatalog.BuiltIn;
        Check(catalog.Models.Count==4&&catalog.Diagnostics.Count==0,"built-in catalog");
        Check(catalog.Find("2602B")?.Id=="keithley.2602b","legacy alias");
        Check(catalog.Find("keithley.2602b")!.ImplementsSourceMeter,"existing implementation");
        Check(catalog.Models.Where(m=>m.Id.StartsWith("pss.")).All(m=>!m.ImplementsSourceMeter&&m.Ranges.Count==0),"PSS remains unimplemented with no invented ranges");
        Check(catalog.Models.SelectMany(m=>m.Ranges).All(r=>!r.Verified),"business candidates must not imply protocol verification");
    }
}
