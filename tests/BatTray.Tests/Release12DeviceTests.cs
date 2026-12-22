using BatTray.Core.Hid;
using BatTray.Core.Hid.Protocols;
using BatTray.Core.Models;
using BatTray.Core.Providers;

namespace BatTray.Tests;

/// <summary>
/// Models added in 1.2.0: every id must reach the reader written for it, and ids left out on purpose must stay unread.
/// Frames marked "capture" are published captures of the real device.
/// </summary>
public class Release12DeviceTests
{
    // ---------- Which reader takes each id ----------

    /// <summary>The first reader that takes the device, as the provider chooses it.</summary>
    private static IHidBatteryProtocol? Chosen(params HidCollectionInfo[] collections)
    {
        var receiver = new HidReceiver(collections);
        return HidDongleBatteryProvider.DefaultProtocols().FirstOrDefault(p => p.CanHandle(receiver));
    }

    private static void AssertChosen<T>(ushort vid, string pids, Func<ushort, HidCollectionInfo[]> collections)
    {
        foreach (var pid in Pids(pids))
        {
            var protocol = Chosen(collections(pid));
            Assert.True(protocol is T, $"{vid:X4}:{pid:X4} is read by {protocol?.Name ?? "nobody"}, expected {typeof(T).Name}");
        }
    }

    private static IEnumerable<ushort> Pids(string list) => list.Split(' ').Select(p => Convert.ToUInt16(p, 16));

    [Theory]
    [InlineData(0x3554, "F508 F509 F507 F50D F50F F510 F517 F515 FB44 FB43 F5DF F5DC F5DE F5BC FB2D F527 F53E F53C F59A F52D F520 F523 F5BB F522")]
    [InlineData(0x3554, "F548 F54B F549 F575 F577 F576 F54F F54C F55F F54D F54E FB08 FB09 F57C F57D FB5A F511 FB56 FB49 F50B FB4A FB4B FB50 FB52 FB54 FB58")]
    [InlineData(0x3710, "5502 3524 3414 3510")]
    [InlineData(0x373B, "1273 1272 101A 101B 104B 12CC 129D 11FE 1017 1115 11E4 128E 10C9")]
    [InlineData(0x391D, "102D 1039 1A05 1A1A 1A2F 1A30 1A31 1A32")]
    [InlineData(0x379A, "3328 0CEC 3319")]
    [InlineData(0x3770, "0100 0300")]
    [InlineData(0x14A5, "C018")]
    [InlineData(0x260D, "1117")]
    public void GetPower_NewModels(int vid, string pids)
    {
        AssertChosen<GetPowerProtocol>((ushort)vid, pids, pid => [Coll((ushort)vid, pid, 0xFF02, 0x0002, 17, 17)]);

        // Several brands share these vendor ids: with other report lengths or on another page nothing is sent.
        foreach (var pid in Pids(pids))
        {
            Assert.IsNotType<GetPowerProtocol>(Chosen(Coll((ushort)vid, pid, 0xFF02, 0x0002, 20, 20)));
            Assert.IsNotType<GetPowerProtocol>(Chosen(Coll((ushort)vid, pid, 0xFF04, 0x0002, 17, 17)));
        }
    }

    [Fact]
    public void GetPower_OlderModels_KeepTheirRule() =>
        Assert.IsType<GetPowerProtocol>(Chosen(Coll(0x3554, 0xF58A, 0xFF04, 0x0002, 32, 32)));

    [Fact]
    public void GetPower_ModelsAreUnique() =>
        Assert.Empty(GetPowerProtocol.Models.GroupBy(m => (m.VendorId, m.ProductId)).Where(g => g.Count() > 1).Select(g => g.Key));

    [Theory]
    [InlineData(0x373E, "0047 0046 0022 0021 003B 003A 006B 006A 0033 0032 0084 0054")]
    [InlineData(0x37B0, "0048 0001 002E 0036 0058 005A")]
    [InlineData(0x36A7, "A881 A869 A886 A857 A863 A864 A859 A872 A873 A875 A882")]
    public void Aurora_NewModels(int vid, string pids) =>
        AssertChosen<SinoWealthAuroraProtocol>((ushort)vid, pids, pid => [Coll((ushort)vid, pid, 0xFFFF, 0x0000, featLen: 65)]);

    [Fact]
    public void Razer_NewModels()
    {
        AssertChosen<RazerProtocol>(0x1532, "00E2 00E3 00EA 00EB 00E7 00E8 00A4 0277 027B 02C2 02C4 02CC",
            pid => [Coll(0x1532, pid, 0x0001, 0x0002, featLen: 91)]);
        Assert.Contains((ushort)0x00A4, RazerProtocol.MouseProducts);
        Assert.Contains((ushort)0x02CC, RazerProtocol.KeyboardProducts);
    }

    [Fact]
    public void Headsets_NewModels()
    {
        AssertChosen<RazerHeadsetProtocol>(0x1532, "056C 0574", pid => [Coll(0x1532, pid, 0xFF14, 0x0001, 64, 64, iface: 3)]);
        AssertChosen<RazerHeadsetProtocol>(0x1532, "0536", pid => [Coll(0x1532, pid, 0xFF00, 0x0001, featLen: 64, iface: 3)]);
        AssertChosen<AudezeMaxwellProtocol>(0x3329, "4BA9", pid => [Coll(0x3329, pid, 0xFF13, 0x0001, 62, 62, iface: 5)]);
        AssertChosen<JabraGnpProtocol>(0x0B0E, "24C7 24C8 24C9 24CA 2E50 2E56 2E57 2517 2518 2519 2546 2547",
            pid => [Coll(0x0B0E, pid, 0xFF00, 0x0001, 64, 64)]);
        AssertChosen<JblQuantumProtocol>(0x0ECB, "2069 2088 203E 203C", pid => [Coll(0x0ECB, pid, 0xFF13, 0x0001, featLen: 64, iface: 5)]);
        AssertChosen<MchoseHeadsetProtocol>(0x3837, "6013", pid => [Coll(0x3837, pid, 0xFF07, 0x0222, 64, 64)]);
        AssertChosen<AirohaRaceDongleProtocol>(0x34F0, "3210 5310", pid => [Coll(0x34F0, pid, 0xFF13, 0x0001, 62, 62)]);
        AssertChosen<RogProtocol>(0x0B05, "1E6B 1D41 1B82", pid => [Coll(0x0B05, pid, 0xFF00, 0x0001, 64, 64, iface: 3)]);
    }

    [Fact]
    public void HyperX_NewModels()
    {
        AssertChosen<HyperXProtocol>(0x03F0, "0FCC", pid => [Coll(0x03F0, pid, 0xFF13, 0x0001, 62, 62)]);
        AssertChosen<HyperXProtocol>(0x03F0, "0795", pid => [Coll(0x03F0, pid, 0xFF90, 0x0303, 64, 64)]);
        AssertChosen<HyperXProtocol>(0x03F0, "01C6 03C6 0DC5", pid => [Coll(0x03F0, pid, 0x01C0, 0x0001, 64, 64, iface: 3)]);
        AssertChosen<HyperXProtocol>(0x03F0, "0FAE", pid => [Coll(0x03F0, pid, 0x01C0, 0x0001, 32, 32, iface: 3)]);
        AssertChosen<HyperXProtocol>(0x03F0, "0BB8 0AB8 06BF", pid => [Coll(0x03F0, pid, 0xFF00, 0x0001, 64, 64)]);
        Assert.Null(Chosen(Coll(0x03F0, 0x0FAE, 0x000C, 0x0001, 32, 32, iface: 3)));
    }

    [Fact]
    public void SteelSeries_NewModels()
    {
        AssertChosen<SteelSeriesProtocol>(0x1038, "12E5", pid => [Coll(0x1038, pid, 0xFF00, 0x0001, 64, 64, iface: 4)]);
        AssertChosen<SteelSeriesProtocol>(0x1038, "12C4", pid => [Coll(0x1038, pid, 0xFFC0, 0x0001, 64, 64, iface: 0)]);
        AssertChosen<SteelSeriesProtocol>(0x1038, "2317 2264 22AB", pid => [Coll(0x1038, pid, 0xFFC0, 0x0001, 64, 64, iface: 3)]);
        AssertChosen<SteelSeriesProtocol>(0x1038, "12D0 12D2", pid => [Coll(0x1038, pid, 0xFF43, 0x0202, 64, 64, iface: 3)]);
        AssertChosen<SteelSeriesProtocol>(0x1038, "1644 1646", pid => [Coll(0x1038, pid, 0xFFC0, 0x0001, 65, 65, iface: 1)]);
        Assert.Null(Chosen(Coll(0x1038, 0x1644, 0xFFC1, 0x0001, 0, 65, iface: 1))); // the send-only neighbour
    }

    [Fact]
    public void Mice_NewModels()
    {
        AssertChosen<GloriousFamilyProtocol>(0x258A, "2027 2015 2031 2018 2039 201D 2035 201B 2019 201C",
            pid => [Coll(0x258A, pid, 0xFF00, 0x0001, featLen: 65)]);
        AssertChosen<CorsairProtocol>(0x1B1C, "2B34 2B35 2B28 2B29 2B25", pid => [Coll(0x1B1C, pid, 0xFF02, 0x0002, 17, 17)]);
        AssertChosen<RogProtocol>(0x0B05, "19F4 1A8D 1AF5 1AF3 1C57 1C56 1C5A", pid => [Coll(0x0B05, pid, 0xFF01, 0x0001, 65, 65, iface: 0)]);
        AssertChosen<RogProtocol>(0x0B05, "1A24", pid => [Coll(0x0B05, pid, 0xFF01, 0x0001, 65, 65, iface: 2)]);
        AssertChosen<RogProtocol>(0x0B05, "1CD3 1CD5", pid => [Coll(0x0B05, pid, 0xFF01, 0x0001, 65, 65, iface: 3)]);
        AssertChosen<VaxeeProtocol>(0x3057, "2001 1001 0005 1003 1004 1005 1006 1007 1008 1009 1010 1012 1013",
            pid => [Coll(0x3057, pid, 0xFF05, 0x0001, featLen: 64)]);
        AssertChosen<MchoseProtocol>(0x3837, "4015 4016 4018 4019 4021 4023", pid => [Coll(0x3837, pid, 0xFF01, 0x0001, featLen: 65)]);
        AssertChosen<MchoseModernProtocol>(0x3837, "4026 4027 4029 402A 4030 4031 4032 4033 4034 4035 4036 4037 4038",
            pid => [Coll(0x3837, pid, 0xFF01, 0x0001, 64, 64)]);
        AssertChosen<NinjaForceProtocol>(0x093A, "EB02 E010", pid => [Coll(0x093A, pid, 0xFF01, 0x0001, featLen: 16)]);
        AssertChosen<EndgameGearProtocol>(0x3367, "1960",
            pid => [Coll(0x3367, pid, 0xFF02, 0x0002, featLen: 17), Coll(0x3367, pid, 0xFF01, 0x0000, 17)]);
        AssertChosen<GetPowerProtocol>(0x25A7, "FA4A",
            pid => [Coll(0x25A7, pid, 0xFF02, 0x0002, featLen: 17), Coll(0x25A7, pid, 0xFF01, 0x0000, 17)]);
        AssertChosen<FantechProtocol>(0x25A7, "FAB0",
            pid => [Coll(0x25A7, pid, 0xFF02, 0x0002, featLen: 17), Coll(0x25A7, pid, 0xFF01, 0x0001, 17)]);
        AssertChosen<EweadnProtocol>(0x372E, "103D 1027 1026 1033 1055 1029 105E 108D 1014 1015 1028 1056 1019 102A 101F 1020 104F",
            pid => [Coll(0x372E, pid, 0xFF00, 0x0001, featLen: 64)]);
        AssertChosen<DarmosharkProtocol>(0x1915, "0728", pid => [Coll(0x1915, pid, 0xFF0A, 0x0001, 65, 65)]);
        AssertChosen<XentaProtocol>(0x1D57, "2126 212C 2015 FA71 FA61", pid => [Coll(0x1D57, pid, 0x000A, 0x0001, 5)]);
        AssertChosen<XentaProtocol>(0x1D57, "FA60 FA65 FA61", pid => [Coll(0x1D57, pid, 0x000A, 0x0000, 5)]);
        AssertChosen<XentaProtocol>(0x1D57, "FA65", pid => [Coll(0x1D57, pid, 0xFF00, 0x0001, 5)]);
    }

    [Fact]
    public void Keyboards_NewModels()
    {
        AssertChosen<KeychronProtocol>(0x3434, "D050 D051 D052 D053 D054 D055 D056 D060 D029", pid => [Coll(0x3434, pid, 0xFFC1, 0x0001, 64, 64)]);
        AssertChosen<EvisionProtocol>(0x046A, "01E4 01B7 01B2 01AC 01E0 01DE", pid => [Coll(0x046A, pid, 0xFF1C, 0x0092, 64, 64, iface: 1)]);
        AssertChosen<EvisionProtocol>(0x38EE, "000F", pid => [Coll(0x38EE, pid, 0xFF1C, 0x0092, 64, 64, iface: 1)]);
        AssertChosen<EvisionProtocol>(0x373B, "1012", pid => [Coll(0x373B, pid, 0xFF1C, 0x0092, 64, 64, product: "ATK Z87 Dongle")]);
        Assert.Null(Chosen(Coll(0x373B, 0x1012, 0xFF1C, 0x0092, 64, 64, product: "Another keyboard")));

        AssertChosen<AulaKeyboardProtocol>(0x41E4, "2004", pid => [Coll(0x41E4, pid, 0xFF02, 0x0002, 20, 20)]);
        AssertChosen<AulaKeyboardProtocol>(0x258A, "024F 027F 027B 01BB", pid => [Coll(0x258A, pid, 0xFF02, 0x0002, 20, 20)]);
        AssertChosen<AulaKeyboardProtocol>(0x391D, "2A01 2A02", pid => [Coll(0x391D, pid, 0xFF02, 0x0002, 20, 20)]);
        Assert.Null(Chosen(Coll(0x258A, 0x024F, 0xFF02, 0x0002, 64, 64))); // shared vendor id: exact lengths only

        AssertChosen<RongYuanReceiverProtocol>(0x38EE, "0004", pid => [Coll(0x38EE, pid, 0xFFFF, 0x0002, featLen: 65, iface: 2)]);
        AssertChosen<RongYuanReceiverProtocol>(0x39AB, "7000 7003 7006 7007 7008 7009",
            pid => [Coll(0x39AB, pid, 0xFFFF, 0x0002, featLen: 65, iface: 2)]);
    }

    [Fact]
    public void Controllers_NewModels() =>
        AssertChosen<SwitchProProtocol>(0x057E, "2009 2017 2019 201E", pid => [Coll(0x057E, pid, 0x0001, 0x0005, 64, 64)]);

    /// <summary>Ids that never answer, need another layout or are not proven: nothing may be sent to them.</summary>
    [Theory]
    [InlineData(0x3554, 0xFB57)] // VGN F2 on its cable reports nothing
    [InlineData(0x3710, 0x5405)]
    [InlineData(0x3710, 0x7401)]
    [InlineData(0x36A7, 0xA887)]
    [InlineData(0x36A7, 0xA888)]
    [InlineData(0x1915, 0x07A2)] // always 100 % on its cable
    [InlineData(0x1532, 0x056B)]
    [InlineData(0x1532, 0x051C)]
    [InlineData(0x0B05, 0x1AD3)]
    [InlineData(0x3434, 0xD05A)]
    [InlineData(0x3434, 0xD027)]
    [InlineData(0x3434, 0xD024)]
    [InlineData(0x093A, 0xEA01)]
    [InlineData(0x25A7, 0xFA99)]
    [InlineData(0x3738, 0x00BB)]
    public void LeftOutOnPurpose_IsNotRead(int vid, int pid)
    {
        var (v, p) = ((ushort)vid, (ushort)pid);
        foreach (var (page, usage) in new (ushort, ushort)[]
                 {
                     (0xFF00, 0x0001), (0xFF01, 0x0001), (0xFF02, 0x0002), (0xFF0A, 0x0001), (0xFF14, 0x0001),
                     (0xFF1C, 0x0092), (0xFFC1, 0x0001), (0xFFFF, 0x0000),
                 })
        {
            foreach (var (length, feature) in new[] { (17, 0), (17, 17), (64, 64), (65, 65), (0, 16), (0, 65) })
                Assert.Null(Chosen(Coll(v, p, page, usage, length, length, feature, iface: 3)));
        }
    }

    // ---------- Frames ----------

    [Fact]
    public void GetPower_LinkQuery()
    {
        var request = GetPowerProtocol.BuildRequest(GetPowerProtocol.LinkCommand, 17);
        Assert.Equal([0x08, 0x03, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x4A], request);
        Assert.Contains(GetPowerProtocol.Models, m => m is { VendorId: 0x3554, ProductId: 0xF527, LinkFirst: true });
        Assert.DoesNotContain(GetPowerProtocol.Models, m => m is { LinkFirst: true, ExactReports: false }); // models read before 1.2 keep their exchange
        Assert.Null(GetPowerProtocol.ParseLinkReply(Sum55(0x08, 0x03, 1, 0, 0, 0, 0))); // refused: the level is asked anyway

        Assert.True(GetPowerProtocol.ParseLinkReply(Sum55(0x08, 0x03, 0, 0, 0, 1, 1)));
        Assert.False(GetPowerProtocol.ParseLinkReply(Sum55(0x08, 0x03, 0, 0, 0, 1, 0)));
        Assert.Null(GetPowerProtocol.ParseLinkReply(Sum55(0x08, 0x04, 0, 0, 0, 2, 87)));
        Assert.Null(GetPowerProtocol.ParseLinkReply([0x08, 0x03, 0, 0, 0, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]));
    }

    /// <summary>VGN DA family, capture: 87 % at 3.98 V (the seven zero bytes and the sum complete the 17-byte frame).</summary>
    [Fact]
    public void GetPower_VgnReply()
    {
        var reading = GetPowerProtocol.ParseNordicReply(Sum55(0x08, 0x04, 0, 0, 0, 0, 0x57, 0x00, 0x0F, 0x8C));
        Assert.Equal(87, reading?.Percent);
        Assert.False(reading?.Charging);
    }

    [Fact]
    public void Aurora_DirectRequestAndChargingFlag()
    {
        Assert.Equal(2, SinoWealthAuroraProtocol.BuildRequest()[3]);
        var direct = SinoWealthAuroraProtocol.BuildRequest(direct: true);
        Assert.Equal([0, 0, 0, 0, 2, 0, 0x83], direct[..7]);

        byte[] reply = [0, 0xA1, 0, 2, 2, 0, 0x83, 1, 64, 0];
        Assert.Equal(64, SinoWealthAuroraProtocol.ParseReply(reply));
        Assert.True(SinoWealthAuroraProtocol.IsCharging(reply));
        reply[7] = 0;
        Assert.False(SinoWealthAuroraProtocol.IsCharging(reply));
    }

    [Fact]
    public void SteelSeries_ApexKeyboard()
    {
        SteelSeriesProtocol.Model Model(ushort pid) => SteelSeriesProtocol.Models.Single(m => m.ProductId == pid);
        Assert.Equal([0x00, 0xD2], Model(0x1644).Request);
        Assert.Equal([0x00, 0x92], Model(0x1646).Request);
        Assert.Equal(DeviceKind.Keyboard, Model(0x1644).Kind);

        HidBatteryReading? Parse(byte value) => SteelSeriesProtocol.Parse(SteelSeriesProtocol.Parser.ApexKeyboard, [0x00, 0xD2, value, 0]);
        Assert.Equal(95, Parse(20)?.Percent);
        Assert.False(Parse(20)?.Charging);
        Assert.Equal(50, Parse(0x80 | 11)?.Percent);
        Assert.True(Parse(0x80 | 11)?.Charging);
        Assert.Null(Parse(0));
        Assert.Null(Parse(22));
    }

    [Fact]
    public void Razer_BarracudaXChroma()
    {
        var request = RazerHeadsetProtocol.BuildHyperSpeedRequest(0x21, 0x60);
        Assert.Equal([0x02, 0x00, 0x60, 0, 0, 0, 0x04, 0, 0, 0x80, 0x21], request[..11]);
        Assert.Equal(0x02 ^ 0x60 ^ 0x04 ^ 0x80 ^ 0x21, request[62]);

        var reply = new byte[64];
        byte[] head = [0x02, 0x02, 0x60, 0, 0, 0, 0x05, 0, 0x80, 0x80, 0x21, 0x01, 0x01, 45];
        head.CopyTo(reply, 0);
        reply[62] = reply[1..62].Aggregate((a, b) => (byte)(a ^ b));
        Assert.Equal((byte)45, RazerHeadsetProtocol.ParseHyperSpeedReply(reply, 0x21, 0x60));
        Assert.Null(RazerHeadsetProtocol.ParseHyperSpeedReply(reply, 0x21, 0x61));
    }

    /// <summary>MCHOSE R9, capture: 44 %.</summary>
    [Fact]
    public void MchoseR9_Reply()
    {
        byte[] body = [0x55, 0xAA, 0x01, 0x01, 0x03, 0x00, 0x01, 0x0B, 0x01, 0x2C, 0x25];
        HidBatteryReading? reading = null;
        foreach (var offset in new[] { 0, 1 }) // with and without Windows' report id
        {
            var frame = new byte[65];
            body.CopyTo(frame, offset);
            if (MchoseHeadsetProtocol.TryParseReply(frame, out var parsed))
                reading = parsed;
        }
        Assert.Equal(44, reading?.Percent);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void Jbl_ZeroIsNotMeasured(int percent, bool valid) => Assert.Equal(valid, JblQuantumProtocol.IsHidv1Level(percent));

    [Fact]
    public void Rog_ChargingIsUnknownOnReplaceableCells()
    {
        var reply = new byte[65];
        (reply[1], reply[2], reply[5], reply[10]) = (0x12, 0x07, 80, 1);
        var model = RogProtocol.Models.Single(m => m.ProductId == 0x19F4);
        Assert.Equal(80, RogProtocol.ParseReply(reply, model)?.Percent);
        Assert.Null(RogProtocol.ParseReply(reply, model)?.Charging);
        Assert.True(RogProtocol.ParseReply(reply, RogProtocol.Models.Single(m => m.ProductId == 0x1A8D))?.Charging);
    }

    [Fact]
    public void Rapoo_SecondGeneration()
    {
        Assert.Equal("Rapoo VT9 V2", RapooProtocol.ModelName(0x1466));
        Assert.Equal("Rapoo VT3S Max Master", RapooProtocol.ModelName(0x464B));
        Assert.Equal("Rapoo VT9 Pro", RapooProtocol.ModelName(0x1205));
        Assert.Equal("Rapoo VT3 Pro Max", RapooProtocol.ModelName(0x1244));
        Assert.False(RapooProtocol.IsPassiveProduct(0x189F)); // VT3SE: needs a request
        Assert.False(RapooProtocol.IsPassiveProduct(0));

        AssertChosen<RapooProtocol>(0x24AE, "1B0A 4B0A 1475 14A4 1B04 145D 1B0C 1462 14A2 1B07 1477 145B 1451 1452 1B0E 1460 1459 146C 1466 1453 1214",
            pid => [Coll(0x24AE, pid, 0xFF00, 0x0002, 19, iface: 1)]);
        AssertChosen<RapooProtocol>(0x24AE, "1466 4666", pid => [Coll(0x24AE, pid, 0xFF00, 0x0002, 15, iface: 1)]);
        AssertChosen<RapooProtocol>(0x24AE, "1205 4405 1200", pid => [Coll(0x24AE, pid, 0xFF00, 0x0002, 7, iface: 1)]);
        Assert.Null(Chosen(Coll(0x24AE, 0x1466, 0xFF00, 0x0002, 7, iface: 1)));  // legacy length on a new mouse
        Assert.Null(Chosen(Coll(0x24AE, 0x1205, 0xFF00, 0x0002, 19, iface: 1)));
    }

    /// <summary>The receiver names the mouse behind it: the generic 1214 receiver shows the model of the report.</summary>
    [Fact]
    public void Rapoo_ReportNamesTheMouse()
    {
        // Capture of a VT9 on its cable.
        byte[] cable = [0x07, 0x12, 0x04, 0x80, 0x0C, 0x80, 0x0C, 0x02, 0x64, 0x00, 0x03, 0x01, 0x00, 0x14, 0x46, 0x01, 0x02, 0x02, 0x00];
        var status = RapooProtocol.ParseStatusReport(cable, legacy: false);
        Assert.Equal(100, status?.Reading.Percent);
        Assert.Equal("Rapoo VT9 (Gen 2)", RapooProtocol.ModelName(status!.MousePid!.Value));
    }

    /// <summary>CHERRY MX 2.0S: request and reply layout published by an owner's reading (55 %, then 58 % charging).</summary>
    [Fact]
    public void Evision_CherryMx2()
    {
        var request = EvisionProtocol.BuildChecksummedRequest(EvisionProtocol.Mx2Argument);
        Assert.Equal([0x04, 0x20, 0x00, 0x1A, 0x06, 0, 0, 0], request[..8]);
        Assert.Equal([0x04, 0x72, 0x00, 0x1A, 0x03, 0, 0, 0x55], EvisionProtocol.BuildChecksummedRequest()[..8]);

        var onBattery = EvisionProtocol.ParseMx2Reply([0x04, 0x20, 0x00, 0x1A, 0x06, 0, 0, 0, 0x37, 0]);
        Assert.Equal((55, false), (onBattery?.Percent, onBattery?.Charging));
        var charging = EvisionProtocol.ParseMx2Reply([0x04, 0x20, 0x00, 0x1A, 0x06, 0, 0, 0, 0x3A, 1]);
        Assert.Equal((58, true), (charging?.Percent, charging?.Charging));
        Assert.Null(EvisionProtocol.ParseMx2Reply(request)); // the request sent back is not "0 %"
        Assert.Null(EvisionProtocol.ParseMx2Reply([0x04, 0x21, 0x00, 0x1A, 0x06, 0, 0, 0, 0x37, 0]));
    }

    /// <summary>VGN V98 Pro V3 and iLovBee B75, captures: 99 %, 99 % charging, 100 %.</summary>
    [Theory]
    [InlineData(0x63, 0x00, 0xC3, 99, false)]
    [InlineData(0x63, 0x10, 0xD3, 99, true)]
    [InlineData(0x64, 0x01, 0xC5, 100, false)]
    public void VgnKeyboards_Captures(byte level, byte state, byte sum, int percent, bool charging)
    {
        var frame = new byte[20];
        (frame[0], frame[1], frame[2], frame[4], frame[5], frame[6], frame[19]) = (0x13, 0x4A, 0x01, 0x02, level, state, sum);
        var reading = AulaKeyboardProtocol.ParseBattery(frame);
        Assert.Equal(percent, reading?.Percent);
        Assert.Equal(charging, reading?.Charging);
    }

    /// <summary>IPI PIAO, capture of a 12-byte reply: its length byte runs past the end.</summary>
    [Fact]
    public void Eweadn_PiaoShortReply()
    {
        var data = EweadnProtocol.ParseReply([0x03, 0x50, 0x00, 0x0B, 0x00, 0x01, 0xE4, 0x21, 0x07, 0x01, 0x90, 0x65]);
        Assert.NotNull(data);
        var reading = EweadnProtocol.ParseBasics(data);
        Assert.Equal(100, reading?.Percent);
        Assert.True(reading?.Charging);

        Assert.Null(EweadnProtocol.ParseReply([0x03, 0x00, 0x02, 0x00, 0x00])); // asleep
        Assert.Null(EweadnProtocol.ParseReply([0x03, 0x00, 0x02, 0x00, 0x00, 0, 0, 0, 0, 0, 0, 0]));
    }

    [Fact]
    public void Eweadn_RkSequence()
    {
        var request = EweadnProtocol.BuildRequest(0x4F, 0x81, EweadnProtocol.RkSequence);
        Assert.Equal([0x03, 0x22, 0x50, 0x00, 0x02, 0x4F, 0x81], request[..7]);

        byte[] reply = [0x03, 0x50, 0x00, 0x01, 0x02, 0x01, 0x5D, 0x00];
        Assert.Equal([0x5D], EweadnProtocol.ParseReply(reply, EweadnProtocol.RkSequence)!);
        Assert.Null(EweadnProtocol.ParseReply(reply)); // the other mice answer with sequence 0
        reply[5] = 0x00;
        Assert.Null(EweadnProtocol.ParseReply(reply, EweadnProtocol.RkSequence));
    }

    [Fact]
    public void Xenta_NewCodes()
    {
        Assert.Empty(XentaProtocol.Models.GroupBy(m => m.Code).Where(g => g.Count() > 1).Select(g => g.Key));
        HidBatteryReading? Decode(byte code, byte level, byte evt = 0x40) =>
            XentaProtocol.Decode([0x03, code, evt, 0x01, level], agreed: true, cable: false, fa65: false);

        Assert.Equal((62, "Attack Shark G3 Pro"), (Decode(0x0E, 62)?.Percent, Decode(0x0E, 62)?.Name));
        Assert.Equal("Delux M900 Mini", Decode(0x3D, 62)?.Name);
        Assert.Equal("FURYCUBE F1 Pro / F3", Decode(0x05, 62, 0x43)?.Name);
        Assert.Equal(5, Decode(0x0E, 5)?.Percent);
        foreach (byte code in new byte[] { 0x24, 0x85 }) // 1–10 could mean tens there
        {
            Assert.Null(Decode(code, 10)?.Percent);
            Assert.Equal(11, Decode(code, 11)?.Percent);
        }
        Assert.Null(XentaProtocol.Decode([0x03, 0x0E, 0x42, 0x01, 62], true, false, false));
    }

    [Fact]
    public void Keychron_M2_4K() => Assert.Equal("Keychron M2 4K", KeychronProtocol.FourKMouseName(0x0623));

    [Theory]
    [InlineData("Galaxy Able", true)]
    [InlineData("Galaxy Buds4 Pro", true)]
    [InlineData("Galaxy Watch", false)]
    public void GalaxyBuds_Names(string name, bool expected) =>
        Assert.Equal(expected, GalaxyBudsBatteryProvider.LooksLikeGalaxyBuds(name));

    // ---------- A level of 0 and old levels are not readings ----------

    /// <summary>Areson, capture of a receiver of this family: 95 % in report 09, which the reader has to accept.</summary>
    [Fact]
    public void Fantech_ReplyArrivesAsReport09()
    {
        Assert.Equal(95, FantechProtocol.ParseReply([0x09, 0x04, 0, 0, 0, 2, 0x5F, 1], tens: false)?.Reading.Percent);
        Assert.Equal(70, FantechProtocol.ParseReply([0x09, 0x04, 0, 0, 0, 2, 7, 0], tens: true)?.Reading.Percent);
        Assert.Null(FantechProtocol.ParseReply([0x0A, 0x04, 0, 0, 0, 2, 7, 0], tens: true));
    }

    [Fact]
    public void ZeroOnBattery_IsNoReading()
    {
        Assert.Null(EvisionProtocol.ParseChecksummedReply(EvisionProtocol.BuildChecksummedRequest())); // the request sent back
        Assert.Null(EvisionProtocol.ParseMx2Reply([0x04, 0x20, 0x00, 0x1A, 0x06, 0, 0, 0, 0x37, 3]));

        byte[] areson = [0x09, 0x04, 0, 0, 0, 2, 0, 0];
        Assert.Null(GetPowerProtocol.ParseAresonReply(Sum55(areson)));
        areson[7] = 1;
        Assert.Equal(0, GetPowerProtocol.ParseAresonReply(Sum55(areson))?.Percent); // empty, on the charger

        Assert.Null(CorsairProtocol.ParseCompxBattery(Sum55(0x08, 0x04, 0, 0, 0, 2, 0, 0)));
        Assert.Null(CorsairProtocol.ParseCompxBattery(Sum55(0x08, 0x04, 1, 0, 0, 2, 50, 0))); // refused
        Assert.Equal(50, CorsairProtocol.ParseCompxBattery(Sum55(0x08, 0x04, 0, 0, 0, 2, 50, 0))?.Percent);

        var keychron = new byte[64];
        (keychron[0], keychron[1]) = (0xB4, 0x06);
        Assert.Null(KeychronProtocol.ParseReply(keychron));
        Assert.Null(EweadnProtocol.ParseBasics([0x00]));
        Assert.Equal(0, EweadnProtocol.ParseBasics([0x80])?.Percent);
        Assert.Null(HyperXProtocol.ParseCloud3Level([0x66, 0x89, 0, 0, 0]));
        Assert.Null(VaxeeProtocol.ParseBattery(VaxeeProtocol.BuildRequest(VaxeeProtocol.BatteryCommand)));
        Assert.Null(SteelSeriesProtocol.Parse(SteelSeriesProtocol.Parser.Arctis9, [0, 0x20, 0, 0, 0, 0, 0]));

        // Airoha headsets report 0 just after they are switched on.
        byte[] race = [0x07, 0x09, 0x80, 0x05, 0x5D, 0x05, 0x00, 0xD6, 0x0C, 0x00, 0x00, 61, 0, 0];
        Assert.Equal(61, AirohaRaceDongleProtocol.ParseAnswer(race));
        race[11] = 0;
        Assert.Null(AirohaRaceDongleProtocol.ParseAnswer(race));
    }

    [Fact]
    public void Xenta_ExternalPowerAndX6()
    {
        HidBatteryReading? Decode(byte code, byte state, byte level) => XentaProtocol.Decode([0x03, code, 0x40, state, level], true, false, false);

        Assert.Equal((100, true), (Decode(0x55, 2, 90)?.Percent, Decode(0x55, 2, 90)?.Charging)); // X11: full
        Assert.Null(Decode(0xE5, 2, 45)?.Percent); // V3 Pro on its dock: the level is frozen, not 100 %
        Assert.True(Decode(0xE5, 2, 45)?.Charging);
        Assert.Null(Decode(0x4E, 2, 67)?.Percent); // X3 Max, seen at 67 %

        // X6 / R1, captures: 80 % on battery, 70 % with state 3 (charging or DPI stage, the sources differ).
        Assert.Equal((80, false), (Decode(0x10, 1, 8)?.Percent, Decode(0x10, 1, 8)?.Charging));
        Assert.Equal((70, null), (Decode(0x10, 3, 7)?.Percent, Decode(0x10, 3, 7)?.Charging));
    }

    /// <summary>Both MCHOSE reports share one collection, whose feature length is that of the long one.</summary>
    [Fact]
    public void Mchose_AsksBothReports()
    {
        var shared = new HidReceiver([Coll(0x3837, 0x4018, 0xFF01, 0x0001, featLen: 65)]);
        Assert.Equal([(byte)0x12, (byte)0x11], MchoseProtocol.FindChannels(shared).Select(c => c.Report));
        var shortOnly = new HidReceiver([Coll(0x3837, 0x4018, 0xFF01, 0x0001, featLen: 21)]);
        Assert.Equal([(byte)0x11], MchoseProtocol.FindChannels(shortOnly).Select(c => c.Report));
    }

    [Fact]
    public void MchoseModern_NeverUsesTheFirmwareChannel()
    {
        var protocol = new MchoseModernProtocol();
        Assert.False(protocol.CanHandle(new HidReceiver([Coll(0x3837, 0x4030, 0xFF0B, 0x0104, 64, 64)])));
        Assert.True(protocol.CanHandle(new HidReceiver([Coll(0x3837, 0x4030, 0xFF0B, 0x0104, 64, 64), Coll(0x3837, 0x4030, 0xFF01, 0x0001, 64, 64)])));
    }

    // ---------- Headsets with two USB ids ----------

    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    private static Device Headset(string id, int percent, bool? charging, int minutesAgo = 0) =>
        new(id, "HyperX Cloud II Core Wireless", DeviceKind.Headset, percent, Now.AddMinutes(-minutesAgo), "test", charging);

    [Fact]
    public void Twins_AreShownOnce()
    {
        var main = Headset("usb:03F00995:a", 48, false);
        var charging = Headset("usb:03F00795:b", 49, true);
        var other = new Device("usb:1532008F:c", "Mouse", DeviceKind.Mouse, 80, Now);

        var merged = HidDongleBatteryProvider.MergeTwins([other, main, charging]);
        Assert.Equal(["usb:1532008F:c", "usb:03F00995:a"], merged.Select(d => d.Id));
        Assert.Equal((49, true), (merged[1].BatteryPercent, merged[1].Charging));

        // Not charging and no newer: the main id's own reading stays.
        merged = HidDongleBatteryProvider.MergeTwins([main, Headset("usb:03F00795:b", 40, false, minutesAgo: 5)]);
        Assert.Equal(48, Assert.Single(merged).BatteryPercent);

        // An old "charging" of the second id does not hide the main id's new level.
        merged = HidDongleBatteryProvider.MergeTwins([main, Headset("usb:03F00795:b", 90, true, minutesAgo: 5)]);
        Assert.Equal(48, Assert.Single(merged).BatteryPercent);

        // The main id went quiet: the newer level wins.
        merged = HidDongleBatteryProvider.MergeTwins([Headset("usb:0B051B84:a", 30, false, minutesAgo: 9), Headset("usb:0B051B82:b", 60, false)]);
        Assert.Equal(("usb:0B051B84:a", 60), (Assert.Single(merged).Id, merged[0].BatteryPercent));
    }

    [Fact]
    public void Twins_AloneOrAmbiguous_AreLeftAsTheyAre()
    {
        var alone = Headset("usb:03F00795:b", 49, true);
        Assert.Same(alone, Assert.Single(HidDongleBatteryProvider.MergeTwins([alone])));

        Device[] two = [Headset("usb:03F00995:a", 48, false), Headset("usb:03F00995:c", 70, false), alone];
        Assert.Equal(two, HidDongleBatteryProvider.MergeTwins(two));
    }

    // ---------- Helpers ----------

    private static byte[] Sum55(params byte[] head)
    {
        var frame = new byte[17];
        head.CopyTo(frame, 0);
        frame[16] = GetPowerProtocol.ComputeChecksum(frame.AsSpan(0, 16));
        return frame;
    }

    private static HidCollectionInfo Coll(ushort vid, ushort pid, ushort page, ushort usage,
        int inLen = 0, int outLen = 0, int featLen = 0, int iface = 0, string product = "Wireless Receiver") =>
        new($@"\\?\HID#VID_{vid:X4}&PID_{pid:X4}#x", $@"HID\VID_{vid:X4}&PID_{pid:X4}\X", Guid.Empty, vid, pid, 1,
            page, usage, inLen, outLen, featLen, iface, "Vendor", product, []);
}
