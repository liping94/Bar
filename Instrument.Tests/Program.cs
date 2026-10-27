using System.Globalization;
using Instrument.Implements;
using Instrument.Interfaces;
using Instrument.Models;
using Instrument.Tests;

var tests = new (string Name, Action Test)[]
{
    ("source range units, precision, validation and controlled discovery", SourceRangeTests.UnitsAndCatalog),
    ("communication options are validated", CommunicationOptionsAreValidated),
    ("communication interface stays protocol-neutral", CommunicationInterfaceStaysProtocolNeutral),
    ("instrument owns a single command terminator", InstrumentOwnsSingleCommandTerminator),
    ("DMM6500 DC voltage auto range", Dmm6500DcVoltageAutoRange),
    ("DMM6500 fixed range and NPLC use invariant culture", Dmm6500FixedRangeAndNplcUseInvariantCulture),
    ("DMM6500 resistance functions", Dmm6500ResistanceFunctions),
    ("DMM6500 errors and invalid inputs", Dmm6500ErrorsAndInvalidInputs),
    ("DMM7512 routes modules independently", Dmm7512RoutesModulesIndependently),
    ("DMM7512 rolls back module1 when module2 open fails", Dmm7512RollsBackModule1WhenModule2OpenFails),
    ("2602B exposes fixed TSP channels", Keithley2602BExposesFixedTspChannels),
    ("2602B packages TSP scripts", Keithley2602BPackagesTspScripts),
    ("2602B reads TSP data and error queue", Keithley2602BReadsTspDataAndErrorQueue),
    ("2602B direct pulse output does not mutate options", Keithley2602BDirectPulseOutputDoesNotMutateOptions),
    ("source meter lifecycle and disconnected operations", SourceMeterLifecycleAndDisconnectedOperations)
};

foreach (var (name, test) in tests)
{
    test();
    Console.WriteLine($"PASS {name}");
}

Console.WriteLine($"{tests.Length} tests passed.");

static void CommunicationOptionsAreValidated()
{
    using var tcp = CommunicationFactory.Create(new InstrumentOptions
    {
        CommunicationType = CommunicationType.Tcp,
        IpAddress = "192.168.1.10",
        Port = 5025,
        Timeout = 3000
    });
    AssertTrue(tcp is TcpCommunication);

    using var visa = CommunicationFactory.Create(new InstrumentOptions
    {
        CommunicationType = CommunicationType.Visa,
        VisaResourceName = "TCPIP0::192.168.1.10::inst0::INSTR",
        Timeout = 3000
    });
    AssertTrue(visa is VisaCommunication);

    AssertThrows<ArgumentException>(() =>
        CommunicationFactory.Create(new InstrumentOptions
        {
            CommunicationType = CommunicationType.Tcp,
            IpAddress = "192.168.1.10"
        }));

    AssertThrows<ArgumentException>(() =>
        CommunicationFactory.Create(new InstrumentOptions
        {
            CommunicationType = CommunicationType.Visa
        }));

    AssertThrows<ArgumentOutOfRangeException>(() =>
        CommunicationFactory.Create(new InstrumentOptions
        {
            CommunicationType = CommunicationType.Tcp,
            IpAddress = "192.168.1.10",
            Port = 0
        }));

    AssertThrows<ArgumentOutOfRangeException>(() =>
        CommunicationFactory.Create(new InstrumentOptions
        {
            CommunicationType = CommunicationType.Tcp,
            IpAddress = "192.168.1.10",
            Port = 5025,
            Timeout = 0
        }));
}

static void CommunicationInterfaceStaysProtocolNeutral()
{
    var names = typeof(ICommunication).GetMembers().Select(member => member.Name).ToArray();
    AssertFalse(names.Any(name => name.Contains("Scpi", StringComparison.OrdinalIgnoreCase)));
    AssertFalse(names.Any(name => name.Contains("Tsp", StringComparison.OrdinalIgnoreCase)));
    AssertEqual(null, typeof(KeithleyDmm7512).GetProperty("Commands"));
    AssertTrue(typeof(ISourceMeter).GetInterfaces().Contains(typeof(IInstrument)));
    AssertTrue(typeof(IDigitalMultimeter).GetInterfaces().Contains(typeof(IInstrument)));
}

static void InstrumentOwnsSingleCommandTerminator()
{
    var communication = ConnectedMock();
    communication.EnqueueResponse("  OK  ");
    using var meter = new KeithleyDmm6500(communication);

    meter.Commands.Execute("*RST");
    meter.Commands.Execute("*CLS\n");
    var response = meter.Commands.Query("*IDN?\r\n");

    AssertEqual("OK", response);
    AssertSequence(
        new[] { "*RST\n", "*CLS\n", "*IDN?\n" },
        communication.Commands);
}

static void Dmm6500DcVoltageAutoRange()
{
    var communication = ConnectedMock();
    communication.EnqueueResponse("1.234E+00");
    using var meter = new KeithleyDmm6500(communication);

    var measurement = meter.MeasureDcVoltage();

    AssertClose(1.234, measurement.Value);
    AssertEqual(MeasurementFunction.Voltage, measurement.Function);
    AssertEqual("dmm6500", measurement.Channel);
    AssertEqual("1.234E+00", measurement.RawResponse);
    AssertSequence(
        new[]
        {
            "SENS:FUNC \"VOLT:DC\"\n",
            "SENS:VOLT:DC:RANG:AUTO ON\n",
            "READ?\n"
        },
        communication.Commands);
}

static void Dmm6500FixedRangeAndNplcUseInvariantCulture()
{
    var originalCulture = CultureInfo.CurrentCulture;
    try
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");

        var communication = ConnectedMock();
        communication.EnqueueResponse("-1.25E-06");
        using var meter = new KeithleyDmm6500(communication);

        var measurement = meter.MeasureDcCurrent(0.01, 1.5);

        AssertClose(-1.25E-06, measurement.Value);
        AssertEqual(MeasurementFunction.Current, measurement.Function);
        AssertSequence(
            new[]
            {
                "SENS:FUNC \"CURR:DC\"\n",
                "SENS:CURR:DC:RANG:AUTO OFF\n",
                "SENS:CURR:DC:RANG 0.01\n",
                "SENS:CURR:DC:NPLC 1.5\n",
                "READ?\n"
            },
            communication.Commands);
    }
    finally
    {
        CultureInfo.CurrentCulture = originalCulture;
        CultureInfo.CurrentUICulture = originalCulture;
    }
}

static void Dmm6500ResistanceFunctions()
{
    var communication = ConnectedMock();
    communication.EnqueueResponse("1000");
    communication.EnqueueResponse("2.5E+03");
    using var meter = new KeithleyDmm6500(communication);

    var resistance = meter.MeasureResistance(nplc: 0.02);
    var fourWire = meter.MeasureFourWireResistance(range: 1000);

    AssertClose(1000, resistance.Value);
    AssertEqual(MeasurementFunction.Resistance, resistance.Function);
    AssertClose(2500, fourWire.Value);
    AssertEqual(MeasurementFunction.FourWireResistance, fourWire.Function);
    AssertSequence(
        new[]
        {
            "SENS:FUNC \"RES\"\n",
            "SENS:RES:RANG:AUTO ON\n",
            "SENS:RES:NPLC 0.02\n",
            "READ?\n",
            "SENS:FUNC \"FRES\"\n",
            "SENS:FRES:RANG:AUTO OFF\n",
            "SENS:FRES:RANG 1000\n",
            "READ?\n"
        },
        communication.Commands);
}

static void Dmm6500ErrorsAndInvalidInputs()
{
    var communication = ConnectedMock();
    communication.EnqueueResponse("-222,\"Data out of range\"");
    using var meter = new KeithleyDmm6500(communication);

    var error = meter.GetNextError();
    AssertEqual(-222, error.Code);
    AssertEqual("Data out of range", error.Message);
    AssertEqual("-222,\"Data out of range\"", error.RawResponse);
    AssertSequence(new[] { "SYST:ERR?\n" }, communication.Commands);

    AssertThrows<ArgumentOutOfRangeException>(() => meter.MeasureDcVoltage(0));
    AssertThrows<ArgumentOutOfRangeException>(() => meter.MeasureDcVoltage(double.NaN));
    AssertThrows<ArgumentOutOfRangeException>(() => meter.MeasureDcVoltage(nplc: double.PositiveInfinity));

    var malformed = ConnectedMock();
    malformed.EnqueueResponse("not-a-number");
    using var malformedMeter = new KeithleyDmm6500(malformed);
    AssertThrows<InstrumentCommandException>(() => malformedMeter.MeasureDcVoltage());

    var malformedError = ConnectedMock();
    malformedError.EnqueueResponse("bad-response");
    using var malformedErrorMeter = new KeithleyDmm6500(malformedError);
    AssertThrows<InstrumentCommandException>(() => malformedErrorMeter.GetNextError());

    using var disconnected = new KeithleyDmm6500(new MockCommunication());
    AssertThrows<InstrumentNotConnectedException>(() => disconnected.MeasureDcVoltage());
}

static void Dmm7512RoutesModulesIndependently()
{
    var module1 = new MockCommunication();
    var module2 = new MockCommunication();
    using var meter = new KeithleyDmm7512(module1, module2);

    meter.Open();
    AssertTrue(meter.IsConnected);
    AssertEqual(1, module1.OpenCount);
    AssertEqual(1, module2.OpenCount);

    module1.EnqueueResponse("10");
    module2.EnqueueResponse("0.2");

    var voltage = meter.Module1.MeasureDcVoltage(range: 10);
    var current = meter.Module2.MeasureDcCurrent(range: 0.1, nplc: 0.5);

    AssertEqual("module1", voltage.Channel);
    AssertEqual("module2", current.Channel);
    AssertSequence(
        new[]
        {
            "SENS:FUNC \"VOLT:DC\"\n",
            "SENS:VOLT:DC:RANG:AUTO OFF\n",
            "SENS:VOLT:DC:RANG 10\n",
            "READ?\n"
        },
        module1.Commands);
    AssertSequence(
        new[]
        {
            "SENS:FUNC \"CURR:DC\"\n",
            "SENS:CURR:DC:RANG:AUTO OFF\n",
            "SENS:CURR:DC:RANG 0.10000000000000001\n",
            "SENS:CURR:DC:NPLC 0.5\n",
            "READ?\n"
        },
        module2.Commands);

    meter.Close();
    AssertFalse(meter.IsConnected);
    AssertEqual(1, module2.CloseCount);
    AssertEqual(1, module1.CloseCount);
}

static void Dmm7512RollsBackModule1WhenModule2OpenFails()
{
    var module1 = new MockCommunication();
    var module2 = new MockCommunication { FailOpen = true };
    using var meter = new KeithleyDmm7512(module1, module2);

    AssertThrows<InvalidOperationException>(() => meter.Open());

    AssertEqual(1, module1.OpenCount);
    AssertEqual(1, module1.CloseCount);
    AssertFalse(module1.IsConnected);
    AssertEqual(1, module2.OpenCount);
    AssertFalse(module2.IsConnected);
}

static void Keithley2602BExposesFixedTspChannels()
{
    var communication = ConnectedMock();
    communication.EnqueueResponse("KEITHLEY,2602B");
    using var meter = new Keithley2602B(communication);

    AssertTrue(meter is ISourceMeter);
    AssertFalse(typeof(IDigitalMultimeter).IsAssignableFrom(typeof(Keithley2602B)));
    AssertEqual("a", meter.ChannelA.Name);
    AssertEqual("b", meter.ChannelB.Name);
    AssertEqual("smua", meter.ChannelA.TspName);
    AssertEqual("smub", meter.ChannelB.TspName);
    AssertEqual("a", meter.Channel("A").Name);
    AssertEqual("b", meter.Channel("b").Name);
    AssertThrows<KeyNotFoundException>(() => meter.Channel("c"));

    var idn = meter.Commands.Query("*IDN?");
    AssertEqual("KEITHLEY,2602B", idn);
    AssertSequence(new[] { "*IDN?\n" }, communication.Commands);
}

static void Keithley2602BPackagesTspScripts()
{
    var communication = ConnectedMock();
    using var meter = new Keithley2602B(communication);

    meter.ChannelA.PulseConfigDiv(3);
    var script = OnlyCommand(communication);

    AssertTrue(script.StartsWith("loadandrunscript testScript", StringComparison.Ordinal));
    AssertContains("function sweep_current_level(", script);
    AssertContains("smua.trigger.source.action = smua.ENABLE", script);
    AssertContains("smua.trigger.source.pulsewidth = pulse_width", script);
    AssertContains("endscript\n", script);
    AssertFalse(script.EndsWith("\n\n", StringComparison.Ordinal));
    AssertDoesNotContain("smua.trigger.source.action = smua.ENABLE)", script);
    AssertDoesNotContain("smua.trigger.source.pulsewidth = pulse_width)", script);

    communication.Commands.Clear();
    meter.ChannelA.PulseScanTest(0, 1, 100, 200, 3, 5);
    var pulseScan = OnlyCommand(communication);
    AssertContains("sweep_current_level(starti, stopi", pulseScan);
    AssertDoesNotContain("lsweep_current_level", pulseScan);
}

static void Keithley2602BReadsTspDataAndErrorQueue()
{
    var communication = ConnectedMock();
    communication.EnqueueResponse("-2.5E-06");
    communication.EnqueueResponse("3.3");
    using var meter = new Keithley2602B(communication);

    var voltage = 0d;
    var current = 0d;
    var error = meter.ChannelA.DirectTestDataContinue(ref voltage, ref current);

    AssertEqual(string.Empty, error);
    AssertClose(-2.5, current);
    AssertClose(3.3, voltage);
    AssertContains("print(smua.measure.i())", communication.Commands[0]);
    AssertContains("print(smua.measure.v())", communication.Commands[0]);

    var failing = ConnectedMock();
    failing.ReadFailuresRemaining = 1;
    failing.EnqueueResponse("-100,\"Broken script\"");
    using var failingMeter = new Keithley2602B(failing);

    voltage = 0d;
    current = 0d;
    error = failingMeter.ChannelA.DirectTestDataPulse(ref voltage, ref current);

    AssertContains("仪表错误: -100,\"Broken script\"", error);
    AssertContains("printbuffer(1,1,MyBufferCura)", failing.Commands[0]);
    AssertContains("print(errorqueue.next())\n", failing.Commands[1]);
}

static void Keithley2602BDirectPulseOutputDoesNotMutateOptions()
{
    var originalCulture = CultureInfo.CurrentCulture;
    try
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");

        var communication = ConnectedMock();
        using var meter = new Keithley2602B(communication);
        meter.ChannelB.MeasurementDelay = 1.5;
        var options = new DirectCurOutPulseOption
        {
            DcCurVal = 12.3,
            VoltageLimit = 5.5,
            PulseWidth = 25,
            PulsePeriod = 50,
            Nplc = 0.01,
            TriggerOff = new List<int> { 4 },
            TriggerOut = new List<int> { 1 },
            SourceTimerIndex = 1,
            MeasureTimerIndex = 2,
            EndPulseTimerIndex = 3
        };

        meter.ChannelB.DirectCurOutPulseOrDc(options);
        var script = OnlyCommand(communication);

        AssertClose(12.3, options.DcCurVal);
        AssertClose(25, options.PulseWidth);
        AssertClose(50, options.PulsePeriod);
        AssertContains("smub.trigger.endsweep.action =smub.SOURCE_IDLE", script);
        AssertContains("smub.source.rangei =0.0123000000", script);
        AssertContains("smub.measure.rangev = 5.500000000", script);
        AssertContains("trigger.timer[2].delay = 1.5000000000", script);
        AssertDoesNotContain("trigger..endsweep", script);
        AssertDoesNotContain("5,500", script);
    }
    finally
    {
        CultureInfo.CurrentCulture = originalCulture;
        CultureInfo.CurrentUICulture = originalCulture;
    }
}

static void SourceMeterLifecycleAndDisconnectedOperations()
{
    var communication = new MockCommunication();
    using var meter = new Keithley2602B(communication);

    AssertFalse(meter.IsConnected);
    AssertThrows<InstrumentNotConnectedException>(() => meter.ChannelA.DisableOutput());

    meter.Open();
    AssertTrue(meter.IsConnected);
    meter.ChannelB.DisableOutput();
    AssertEqual("smub.source.output=0\n", OnlyCommand(communication));

    meter.Close();
    AssertFalse(meter.IsConnected);
}

static MockCommunication ConnectedMock()
{
    var communication = new MockCommunication();
    communication.Open();
    return communication;
}

static string OnlyCommand(MockCommunication communication)
{
    AssertEqual(1, communication.Commands.Count);
    return communication.Commands[0];
}

static void AssertSequence(IReadOnlyList<string> expected, IReadOnlyList<string> actual)
{
    AssertEqual(expected.Count, actual.Count);
    for (var index = 0; index < expected.Count; index++)
        AssertEqual(expected[index], actual[index]);
}

static void AssertEqual<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"Expected [{expected}], actual [{actual}].");
}

static void AssertClose(double expected, double actual, double tolerance = 1E-12)
{
    if (double.IsNaN(actual) || Math.Abs(expected - actual) > tolerance)
        throw new InvalidOperationException($"Expected [{expected}], actual [{actual}].");
}

static void AssertTrue(bool value)
{
    if (!value)
        throw new InvalidOperationException("Expected true.");
}

static void AssertFalse(bool value)
{
    if (value)
        throw new InvalidOperationException("Expected false.");
}

static void AssertContains(string expected, string actual)
{
    if (!actual.Contains(expected, StringComparison.Ordinal))
        throw new InvalidOperationException($"Expected text to contain [{expected}], actual [{actual}].");
}

static void AssertDoesNotContain(string unexpected, string actual)
{
    if (actual.Contains(unexpected, StringComparison.Ordinal))
        throw new InvalidOperationException($"Expected text not to contain [{unexpected}], actual [{actual}].");
}

static void AssertThrows<TException>(Action action)
    where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        return;
    }
    catch (Exception exception)
    {
        throw new InvalidOperationException(
            $"Expected {typeof(TException).Name}, actual {exception.GetType().Name}.",
            exception);
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}
