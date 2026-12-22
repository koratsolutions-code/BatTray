using BatTray.Core.Hid;
using BatTray.Core.Hid.Protocols;
using BatTray.Core.Models;
using BatTray.Core.Providers;

namespace BatTray.Tests;

/// <summary>
/// Regression tests for the device readers corrected in 1.1.3. Where a public capture of the real device exists its
/// bytes are used as they are, instead of frames built by BatTray's own code.
/// </summary>
public class DeviceReaderFixesTests
{
    private static readonly TimeSpan T0 = TimeSpan.FromHours(1);
    private static TimeSpan Seconds(int s) => TimeSpan.FromSeconds(s);
    private static TimeSpan Minutes(int m) => TimeSpan.FromMinutes(m);

    // ---------- Logitech ----------

    [Theory]
    [InlineData(0xC0A0)] // PRO X Superlight 2 DEX
    [InlineData(0xC0A7)] // G304 X
    [InlineData(0xC0A8)] // PRO X 2 SUPERSTRIKE
    [InlineData(0xC352)] // PRO X TKL
    [InlineData(0xC355)] // G515 TKL
    [InlineData(0xC356)] // G915 X
    [InlineData(0x0B1F)] // G733
    [InlineData(0x0AFC)] // PRO X 2
    public void Logitech_MissingProducts_AreRead(int pid) =>
        Assert.True(new LogitechHidppProtocol().CanHandle(new HidReceiver([Collection(0x046D, (ushort)pid, 0xFF00, 0x0002, inLen: 20, outLen: 20, iface: 2)])));

    [Fact]
    public void Logitech_NewHeadsets_UseTheirFamilyCurve()
    {
        foreach (var millivolts in new[] { 3600, 3750, 3850, 3950, 4100 })
        {
            Assert.Equal(LogitechHidppProtocol.HeadsetPercentFromVoltage(0x0AB5, millivolts), LogitechHidppProtocol.HeadsetPercentFromVoltage(0x0B1F, millivolts));
            Assert.Equal(LogitechHidppProtocol.HeadsetPercentFromVoltage(0x0ABA, millivolts), LogitechHidppProtocol.HeadsetPercentFromVoltage(0x0AFC, millivolts));
        }
    }

    // ---------- Nothing / CMF ----------

    /// <summary>Nothing Ear (2): firmware request, its reply and a pushed message, as published in the public capture.</summary>
    private static readonly byte[] Ear2FirmwareRequest = [0x55, 0x60, 0x01, 0x42, 0xC0, 0x00, 0x00, 0x03, 0xE0, 0xD1];
    private static readonly byte[] Ear2FirmwareReply =
        [0x55, 0x60, 0x01, 0x42, 0x40, 0x09, 0x00, 0x03, 0x31, 0x2E, 0x30, 0x2E, 0x31, 0x2E, 0x31, 0x30, 0x31, 0xFA, 0x36];
    private static readonly byte[] Ear2Push = [0x55, 0x00, 0x01, 0x0D, 0xE0, 0x02, 0x00, 0x00, 0x01, 0x00];

    [Fact]
    public void Nothing_FramesMatchTheCapture()
    {
        Assert.Equal(Ear2FirmwareRequest, NothingEarFrames.Frame(0xC042, [], 3));
        Assert.Equal(Ear2FirmwareReply, NothingEarFrames.Frame(0x4042, "1.0.1.101"u8, 3));
    }

    [Fact]
    public void Nothing_ReplyClearsTheRequestBit()
    {
        var reply = NothingEarFrames.Frame(0x4007, [0x03, 0x02, 72, 0x03, 0x80 | 90, 0x04, 55], 1);
        Assert.Equal(new byte[] { 0x55, 0x60, 0x01, 0x07, 0x40, 0x07, 0x00, 0x01 }, reply[..8]);

        Assert.Equal(new EarbudBattery(72, 90, 55, RightCharging: true), NothingEarFrames.FindStatus(reply));
        Assert.Equal(new EarbudBattery(72, 90, 55, RightCharging: true), NothingEarFrames.FindStatus([.. Ear2FirmwareReply, .. Ear2Push, .. reply]));

        reply[^1] ^= 0x01;
        Assert.Null(NothingEarFrames.FindStatus(reply));
    }

    [Fact]
    public void Nothing_PushWithoutCrc()
    {
        byte[] push = [0x55, 0x00, 0x01, 0x01, 0xE0, 0x05, 0x00, 0x00, 0x02, 0x02, 64, 0x03, 0x80 | 60];

        Assert.Equal(new EarbudBattery(64, 60, null, RightCharging: true), NothingEarFrames.FindStatus(push));
        Assert.Equal(new EarbudBattery(64, 60, null, RightCharging: true), NothingEarFrames.FindStatus([.. Ear2Push, .. push, .. Ear2Push]));
        Assert.Null(NothingEarFrames.FindStatus(push[..^1]));
    }

    [Fact]
    public void Nothing_OtherMessagesAreNotLevels()
    {
        Assert.Null(NothingEarFrames.FindStatus(Ear2FirmwareReply));
        Assert.Null(NothingEarFrames.FindStatus(Ear2Push));
        Assert.Null(NothingEarFrames.FindStatus([0x55, 0x00, 0x01, 0x01, 0xE0, 0xFF, 0xFF, 0x00, 0x02, 0x02, 64, 0x03, 60])); // absurd length
        Assert.Null(NothingEarFrames.FindStatus([0x55, 0x55, 0x55]));
    }

    // ---------- Corsair ----------

    [Fact]
    public void Corsair_PrefixedReply_RealLeadByteAndSource()
    {
        byte[] headset = [0x00, 0x01, 0x01, 0x02, 0x00, 0xE8, 0x03, 0x00];
        Assert.Equal(1000, CorsairProtocol.ParseBragiPrefixedReply(headset, 0x09));
        Assert.Null(CorsairProtocol.ParseBragiPrefixedReply(headset, 0x0A)); // slot 1 answers for target 0x09 only
        Assert.Null(CorsairProtocol.ParseBragiPrefixedReply(headset, 0x08));

        byte[] receiver = [0x00, 0x01, 0x00, 0x02, 0x00, 0x08, 0x2A, 0x00];
        Assert.Equal(0x2A08, CorsairProtocol.ParseBragiPrefixedReply(receiver, 0x08));
        Assert.Null(CorsairProtocol.ParseBragiPrefixedReply(receiver, 0x09));

        byte[] second = [0x00, 0x01, 0x02, 0x02, 0x00, 0xF4, 0x01, 0x00];
        Assert.Equal(500, CorsairProtocol.ParseBragiPrefixedReply(second, 0x0A));
        Assert.Null(CorsairProtocol.ParseBragiPrefixedReply([0x00, 0x03, 0x01, 0x02, 0x00, 0xE8, 0x03, 0x00], 0x09));
    }

    [Fact]
    public void Corsair_PlainReply_IgnoresOtherSlotsAndPrefixedFrames()
    {
        byte[] slot2 = [0x00, 0x02, 0x02, 0x00, 0xAC, 0x03, 0x00, 0x00];
        Assert.Null(CorsairProtocol.BragiStatus(slot2, 0x09));
        Assert.Null(CorsairProtocol.BragiStatus(slot2, 0x08));

        // A prefixed reply (to another program) is no answer to a plain request.
        byte[] prefixed = [0x00, 0x01, 0x01, 0x02, 0x00, 0x02, 0x00, 0x00];
        Assert.Null(CorsairProtocol.BragiStatus(prefixed, 0x09));
        prefixed[1] = 0x02;
        Assert.Null(CorsairProtocol.BragiStatus(prefixed, 0x09));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(2, false)] // the usual answer to another program's question
    [InlineData(9, false)]
    [InlineData(10, true)]
    [InlineData(1000, true)]
    [InlineData(1001, false)]
    public void Corsair_LevelPlausibility(int tenths, bool expected) =>
        Assert.Equal(expected, CorsairProtocol.IsPlausibleLevel(tenths));

    [Fact]
    public void Corsair_ChargeState()
    {
        Assert.True(CorsairProtocol.ParseChargeState(1));
        Assert.True(CorsairProtocol.ParseChargeState(3));
        Assert.False(CorsairProtocol.ParseChargeState(0));
        Assert.False(CorsairProtocol.ParseChargeState(2));
        Assert.Null(CorsairProtocol.ParseChargeState(850)); // a late level reply
        Assert.Null(CorsairProtocol.ParseChargeState(null));
    }

    // ---------- HyperX ----------

    [Fact]
    public void HyperX_Stinger2_NeedsItsCollection()
    {
        Assert.True(new HyperXProtocol().CanHandle(new HidReceiver([Collection(0x03F0, 0x0D93, 0xFF90, 0x0303, inLen: 64, outLen: 64, iface: 3)])));
        Assert.False(new HyperXProtocol().CanHandle(new HidReceiver([Collection(0x03F0, 0x0D93, 0xFF13, 0x0001, inLen: 64, outLen: 64, iface: 3)])));
    }

    [Fact]
    public void HyperX_QueryGate_SpacesRounds()
    {
        var gate = new HyperXProtocol.QueryGate(T0, appJustStarted: true);
        Assert.True(gate.TryBegin(T0));
        gate.Succeeded();
        Assert.False(gate.TryBegin(T0 + Seconds(30)));
        Assert.True(gate.TryBegin(T0 + Seconds(60)));
    }

    [Fact]
    public void HyperX_QueryGate_LeavesANewReceiverAlone()
    {
        var gate = new HyperXProtocol.QueryGate(T0, appJustStarted: false);
        Assert.False(gate.TryBegin(T0 + Seconds(14)));
        Assert.True(gate.TryBegin(T0 + Seconds(15)));
    }

    [Fact]
    public void HyperX_QueryGate_BacksOffUntilAnAnswer()
    {
        var gate = new HyperXProtocol.QueryGate(T0, appJustStarted: true);
        var now = T0;
        foreach (var minutes in new[] { 2, 4, 8, 16, 30, 30, 30 })
        {
            Assert.True(gate.TryBegin(now));
            gate.Failed(now);
            Assert.False(gate.TryBegin(now + Minutes(minutes) - Seconds(1)));
            now += Minutes(minutes);
        }

        Assert.True(gate.TryBegin(now));
        gate.Succeeded();
        Assert.True(gate.TryBegin(now + Minutes(1)));
        gate.Failed(now + Minutes(1));
        Assert.True(gate.TryBegin(now + Minutes(3)));
    }

    // ---------- SteelSeries ----------

    [Fact]
    public void SteelSeries_Aerox5And9_FullMark()
    {
        const SteelSeriesProtocol.Parser parser = SteelSeriesProtocol.Parser.AeroxMouseFullMark;
        var full = SteelSeriesProtocol.Parse(parser, [0x00, 0xD2, 0x7F]);
        Assert.Equal(100, full?.Percent);
        Assert.False(full?.Charging);

        var onCharger = SteelSeriesProtocol.Parse(parser, [0x00, 0xD2, 0xFF]);
        Assert.Equal(100, onCharger?.Percent);
        Assert.True(onCharger?.Charging);

        // Every other value reads as on the Aerox 3, where the mark is not a level.
        foreach (byte v in new byte[] { 0, 1, 11, 21, 22, 0x7E, 0x80 | 15, 0xFE })
            Assert.Equal(SteelSeriesProtocol.Parse(SteelSeriesProtocol.Parser.AeroxMouse, [0x00, 0xD2, v]), SteelSeriesProtocol.Parse(parser, [0x00, 0xD2, v]));
        Assert.Null(SteelSeriesProtocol.Parse(SteelSeriesProtocol.Parser.AeroxMouse, [0x00, 0xD2, 0x7F]));
        Assert.Null(SteelSeriesProtocol.Parse(parser, [0x00, 0x40, 0xFF])); // error frame of an unreachable mouse
    }

    [Fact]
    public void SteelSeries_FullMark_OnlyOnAerox5And9()
    {
        var marked = SteelSeriesProtocol.Models.Where(m => m.Parser == SteelSeriesProtocol.Parser.AeroxMouseFullMark).ToList();
        Assert.Equal(10, marked.Count);
        Assert.All(marked, m => Assert.Matches("Aerox [59] Wireless$", m.Name));
        Assert.DoesNotContain(SteelSeriesProtocol.Models, m => m.Parser == SteelSeriesProtocol.Parser.AeroxMouse && m.Name.Contains("Aerox 5"));
        Assert.DoesNotContain(SteelSeriesProtocol.Models, m => m.Parser == SteelSeriesProtocol.Parser.AeroxMouse && m.Name.Contains("Aerox 9"));
    }

    [Fact]
    public void SteelSeries_NovaElite_HeadsetOffIsNotZeroPercent()
    {
        var off = new SteelSeriesNovaEliteProtocol.Status();
        off.Apply([0x07, 0xB7, 0, 0x00, 0x00]);
        off.Apply([0x07, 0xB5, 0x00, 0x00, 0x00]);
        Assert.Null(off.ToReading());

        var charging = new SteelSeriesNovaEliteProtocol.Status();
        charging.Apply([0x07, 0xB7, 0, 0x00, 0x00]);
        charging.Apply([0x07, 0xB5, 0x00, 0x00, 0x02]); // on the cable
        Assert.Equal(0, charging.ToReading()?.Percent);
        Assert.True(charging.ToReading()?.Charging);
    }

    // ---------- Rapoo ----------

    private static byte[] RapooReceiverReport(byte state, byte percent, byte last) =>
        [0x07, 0x20, 0x03, 0x20, 0x03, 0x20, 0x03, state, percent, 0x00, 0x04, 0x84, 0x00, 0x17, 0x46, 0x00, 0x02, 0x03, last];

    [Fact]
    public void Rapoo_StateThreeIsCharging()
    {
        var reading = RapooProtocol.ParseStatusReport(RapooReceiverReport(3, 80, 0xBC), legacy: false)?.Reading;
        Assert.Equal(80, reading?.Percent);
        Assert.True(reading?.Charging);
        Assert.Null(RapooProtocol.ParseStatusReport(RapooReceiverReport(4, 80, 0xBC), legacy: false));
        Assert.Null(RapooProtocol.ParseStatusReport([0xBB, 0xB0, 0x71, 0x84, 0x03, 0x03, 0x5F], legacy: true)); // not a legacy state
    }

    [Fact]
    public void Rapoo_LevelZeroIsNotMeasured()
    {
        var report = RapooProtocol.ParseStatusReport(RapooReceiverReport(1, 0, 0xBC), legacy: false);
        Assert.NotNull(report);
        Assert.Null(report!.Reading.Percent);
        var legacy = RapooProtocol.ParseStatusReport([0xBB, 0xB0, 0x71, 0x84, 0x03, 0x02, 0x00], legacy: true);
        Assert.NotNull(legacy);
        Assert.Null(legacy!.Reading.Percent);
    }

    [Fact]
    public void Rapoo_SwitchedOffOnItsCable_HasNoLevel()
    {
        byte[] cable = [0x07, 0x12, 0x04, 0x80, 0x0C, 0x80, 0x0C, 0x02, 0x01, 0x00, 0x03, 0x01, 0x00, 0x14, 0x46, 0x01, 0x02, 0x02, 0x00];
        var reading = RapooProtocol.ParseStatusReport(cable, legacy: false)?.Reading;
        Assert.NotNull(reading);
        Assert.Null(reading!.Percent);
        Assert.True(reading.Charging);

        cable[8] = 2;
        Assert.Equal(2, RapooProtocol.ParseStatusReport(cable, legacy: false)?.Reading.Percent);
        Assert.Equal(1, RapooProtocol.ParseStatusReport(RapooReceiverReport(1, 1, 0xBC), legacy: false)?.Reading.Percent); // nearly empty
    }

    [Fact]
    public void Rapoo_ReceiverWithoutItsMouse()
    {
        Assert.Null(RapooProtocol.ParseStatusReport(RapooReceiverReport(1, 25, 0x3C), legacy: false));
        Assert.Equal(25, RapooProtocol.ParseStatusReport(RapooReceiverReport(1, 25, 0x3C)[..16], legacy: false)?.Reading.Percent); // no flag in the short report

        // On the cable that byte means nothing.
        var cable = RapooReceiverReport(2, 25, 0x00);
        cable[1] = 0x22;
        Assert.Equal(25, RapooProtocol.ParseStatusReport(cable, legacy: false)?.Reading.Percent);
    }

    // ---------- Galaxy Buds ----------

    private static byte[] BudsExtendedStatus(byte revision, int chargingIndex, byte flags)
    {
        var payload = new byte[64];
        payload[0] = revision;
        payload[2] = 85;
        payload[3] = 72;
        payload[7] = 40;
        payload[chargingIndex] = flags;
        return GalaxyBudsFrames.Frame(GalaxyBudsFrames.ExtendedStatusUpdated, payload);
    }

    [Theory]
    [InlineData("Galaxy Buds2 (1A2B)", 10, 36)]
    [InlineData("Galaxy Buds2 Pro (1A2B)", 11, 43)]
    [InlineData("Galaxy Buds FE (1A2B)", 1, 43)]
    [InlineData("Galaxy Buds3 (1A2B)", 1, 42)]
    [InlineData("Galaxy Buds3 Pro (1A2B)", 1, 42)]
    [InlineData("Galaxy Buds4 (1A2B)", 1, 43)]
    [InlineData("Galaxy Buds4 Pro (1A2B)", 1, 43)]
    public void GalaxyBuds_ChargingFlags(string name, byte revision, int index)
    {
        var layout = GalaxyBudsCharging.ForName(name);
        EarbudBattery? Read(byte flags) => GalaxyBudsFrames.FindStatus(BudsExtendedStatus(revision, index, flags), legacy: false, layout);

        Assert.Equal(new EarbudBattery(85, 72, 40), Read(0x00));
        Assert.Equal(new EarbudBattery(85, 72, 40, LeftCharging: true), Read(0x10));
        Assert.Equal(new EarbudBattery(85, 72, 40, RightCharging: true), Read(0x04));
        Assert.Equal(new EarbudBattery(85, 72, 40, CaseCharging: true), Read(0x01));
        Assert.True(Read(0x14)?.Charging);
        Assert.False(Read(0x01)?.Charging);
    }

    [Theory]
    [InlineData("Galaxy Buds2 (1A2B)", 9)]      // older firmware
    [InlineData("Galaxy Buds2 Pro (1A2B)", 10)] // older firmware
    [InlineData("Galaxy Buds3 FE (1A2B)", 20)]  // position not known
    [InlineData("Galaxy Buds Pro (1A2B)", 20)]  // not reported
    [InlineData("Galaxy Buds+ (1A2B)", 20)]
    [InlineData("My earbuds", 20)]
    public void GalaxyBuds_ChargingUnknown(string name, byte revision)
    {
        var battery = GalaxyBudsFrames.FindStatus(BudsExtendedStatus(revision, 36, 0x15), legacy: false, GalaxyBudsCharging.ForName(name));

        Assert.Equal(85, battery?.Left);
        Assert.Equal(72, battery?.Right);
        Assert.NotNull(battery);
        Assert.Null(battery!.Charging);
        Assert.Null(battery.ToDevice("id", name, DateTimeOffset.UnixEpoch, "source")?.Charging);
    }

    [Fact]
    public void GalaxyBuds_ShortStatus_ChargingFlags()
    {
        var frame = GalaxyBudsFrames.Frame(GalaxyBudsFrames.StatusUpdated, [1, 50, 60, 0, 0, 0, 70, 0x15]);

        Assert.Equal(new EarbudBattery(50, 60, 70, true, true, true), GalaxyBudsFrames.FindStatus(frame, legacy: false, GalaxyBudsCharging.ForName("Galaxy Buds3 FE")));
        Assert.Null(GalaxyBudsFrames.FindStatus(frame, legacy: false, GalaxyBudsCharging.ForName("Galaxy Buds Live"))?.Charging);

        // The short message has its own revision number: the minimum of the long one does not apply.
        byte[] both = [.. BudsExtendedStatus(11, 43, 0x14), .. frame];
        Assert.Equal(new EarbudBattery(50, 60, 70, true, true, true), GalaxyBudsFrames.FindStatus(both, legacy: false, GalaxyBudsCharging.ForName("Galaxy Buds2 Pro")));
    }

    [Fact]
    public void GalaxyBuds_GenericSerialPort_OnlyOnSamsungEarbuds()
    {
        var generic = new Guid("00001101-0000-1000-8000-00805F9B34FB");
        Assert.Contains(generic, GalaxyBudsBatteryProvider.ServicesFor(isSamsung: true));
        Assert.DoesNotContain(generic, GalaxyBudsBatteryProvider.ServicesFor(isSamsung: false));
        Assert.NotEmpty(GalaxyBudsBatteryProvider.ServicesFor(isSamsung: false));

        Assert.True(GalaxyBudsBatteryProvider.IsSamsung("Galaxy Buds Pro (1A2B)", []));
        Assert.False(GalaxyBudsBatteryProvider.IsSamsung("SomeBrand Buds Air", [generic]));
        Assert.True(GalaxyBudsBatteryProvider.IsSamsung("Ana's Buds", [generic, new Guid("f8620674-a1ed-41ab-a8b9-de9ad655729d")]));
        Assert.True(GalaxyBudsBatteryProvider.IsSamsung("Ana's Buds", [new Guid("d908aab5-7a90-4cbe-8641-86a553db0139")]));
    }

    // ---------- Beats ----------

    [Fact]
    public void Beats360_HasOneBattery() => Assert.True(AppleProximity.IsSingleBattery(0x2038));

    private static HidCollectionInfo Collection(ushort vid, ushort pid, ushort page, ushort usage,
        int inLen = 0, int outLen = 0, int featLen = 0, int iface = 0) =>
        new($@"\\?\HID#VID_{vid:X4}&PID_{pid:X4}#x", $@"HID\VID_{vid:X4}&PID_{pid:X4}\X", Guid.Empty, vid, pid, 1,
            page, usage, inLen, outLen, featLen, iface, "Vendor", "Wireless Device", []);
}
