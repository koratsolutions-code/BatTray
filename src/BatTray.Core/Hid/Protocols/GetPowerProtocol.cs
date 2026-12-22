using BatTray.Core.Models;

namespace BatTray.Core.Hid.Protocols;

/// <summary>
/// "GetPower" query used by receivers built on Compx/Areson and Nordic-based reference firmware
/// (Redragon, ATK, VXE, VGN, Dareu, Zaopin, Scyrox, G-Wolves…).
/// </summary>
/// <remarks>
/// Frame format (17 bytes): <c>[report id] [command] … [checksum]</c>, where the checksum makes the sum
/// of all 17 bytes equal 0x55 (mod 256). The request is report 0x08, command 0x04 (GetPower), which
/// is read-only. Two transports exist:
/// <list type="bullet">
///   <item><b>Areson</b>: request sent as a feature report on the vendor collection 0xFF02/0x0002, reply
///         (report 0x09) read from the input collection 0xFF01/0x0000; byte 6 = level 0–10 (×10 %).</item>
///   <item><b>Nordic</b>: request written as an output report on 0xFF02/0x0002 (or 0xFF04/0x0002) and the
///         reply (report 0x08) read from the same collection; byte 6 = percent, byte 7 = cable/charging.</item>
/// </list>
/// While a mouse is on its cable the level follows the charging voltage, so it reads a little high.
/// Only receivers listed in <see cref="Models"/> are ever queried. The models added in 1.2.0 come from the device notes
/// of github.com/HeyOkay/HaloBattery and github.com/qu1ncky/BatteryTray; several vendors share those vendor ids, so
/// they are only asked when their collection has exactly the 17-byte reports of this protocol.
/// </remarks>
public sealed class GetPowerProtocol : IHidBatteryProtocol
{
    public const int FrameLength = 17;
    public const byte Checksum = 0x55;
    public const byte RequestReportId = 0x08;
    public const byte AresonReplyReportId = 0x09;
    public const byte GetPowerCommand = 0x04;

    /// <summary>Read-only radio link query: byte 6 of the reply is 1 while the mouse is linked.</summary>
    public const byte LinkCommand = 0x03;

    private static readonly TimeSpan AresonTimeout = TimeSpan.FromMilliseconds(1800);
    private static readonly TimeSpan NordicTimeout = TimeSpan.FromMilliseconds(1000);

    public enum Transport
    {
        Areson,
        Nordic,
    }

    /// <param name="ProductId">null matches every product of the vendor.</param>
    /// <param name="Name">Model name, or null to use the USB product string (ids shared by several brands).</param>
    /// <param name="ExactReports">Only the FF02:0002 collection with 17-byte input and output reports is asked.</param>
    /// <param name="LinkFirst">The receiver is asked first whether its mouse is linked: some repeat the last level of a mouse
    /// that is off, and F527 stays silent until it has been asked.</param>
    public sealed record Model(ushort VendorId, ushort? ProductId, Transport Transport, string? Name,
        bool ExactReports = false, bool LinkFirst = false);

    private static Model New(ushort vendorId, ushort productId, string? name) =>
        new(vendorId, productId, Transport.Nordic, name, ExactReports: true);

    private static Model Linked(ushort vendorId, ushort productId, string? name) => New(vendorId, productId, name) with { LinkFirst = true };

    /// <summary>Known receivers (wireless dongle and, where listed, the wired/charging cable PID).</summary>
    public static IReadOnlyList<Model> Models { get; } =
    [
        // Compx / Areson
        new(0x25A7, 0xFA07, Transport.Areson, "Redragon wireless mouse"),
        new(0x25A7, 0xFA08, Transport.Areson, "Redragon wireless mouse"),

        // ATK / VXE (0x373B)
        new(0x373B, 0x1031, Transport.Nordic, "ATK F1 Ultimate"),
        new(0x373B, 0x102E, Transport.Nordic, "ATK F1 Ultimate"),
        new(0x373B, 0x11D9, Transport.Nordic, "ATK A9 Ultimate"),
        new(0x373B, 0x11B6, Transport.Nordic, "ATK A9 Ultimate"),
        new(0x373B, 0x104D, Transport.Nordic, "VXE MAD R"),
        new(0x373B, 0x103F, Transport.Nordic, "VXE MAD R"),
        new(0x373B, 0x1040, Transport.Nordic, "VXE MAD R Major Plus"),
        new(0x373B, 0x104C, Transport.Nordic, "VXE MAD R Major Plus"),
        new(0x373B, 0x1085, Transport.Nordic, "VXE R1 SE+"),

        // VXE / VGN / Zaopin / Scyrox (0x3554)
        new(0x3554, 0xF58A, Transport.Nordic, "VXE R1 Pro Max"),
        new(0x3554, 0xF58C, Transport.Nordic, "VXE R1 Pro Max"),
        new(0x3554, 0xF58E, Transport.Nordic, "VXE R1 SE+"),
        new(0x3554, 0xF58F, Transport.Nordic, "VXE R1 SE+"),
        new(0x3554, 0xF503, Transport.Nordic, "VGN F1 Pro"),
        new(0x3554, 0xF502, Transport.Nordic, "VGN F1 Pro"),
        new(0x3554, 0xFB3E, Transport.Nordic, "VGN F2 Pro Max"),
        new(0x3554, 0xFB3D, Transport.Nordic, "VGN F2 Pro Max"),
        new(0x3554, 0xF524, Transport.Nordic, "Zaopin Z2 Mini"),
        new(0x3554, 0xF526, Transport.Nordic, "Zaopin Z2 Mini"),
        new(0x3554, 0xF5F7, Transport.Nordic, "Scyrox V8"),
        new(0x3554, 0xF5F6, Transport.Nordic, "Scyrox V8"),

        // Dareu (0x260D)
        new(0x260D, 0x1175, Transport.Nordic, "Dareu A950 Air"),
        new(0x260D, 0x1193, Transport.Nordic, "Dareu A950 Air"),
        new(0x260D, 0x1154, Transport.Nordic, "Dareu A950 Wing"),
        new(0x260D, 0x1196, Transport.Nordic, "Dareu A950 Wing"),

        // G-Wolves (0x33E4)
        new(0x33E4, 0x3854, Transport.Nordic, "G-Wolves Lycan"),
        new(0x33E4, 0x4719, Transport.Nordic, "G-Wolves Lycan"),

        // Redragon M916 Pro / M913 / G49 and Taidu TSG808 (3554:F55D / F5D5 receivers, F55E cable).
        new(0x3554, 0xF55D, Transport.Nordic, "Redragon wireless mouse"),
        new(0x3554, 0xF5D5, Transport.Nordic, "Redragon wireless mouse"),
        new(0x3554, 0xF55E, Transport.Nordic, "Redragon wireless mouse"),
        // VXE Dragonfly R1, Chimera V2.
        new(0x3554, 0xF505, Transport.Nordic, "VXE Dragonfly R1"),
        new(0x3554, 0xF506, Transport.Nordic, "VXE Dragonfly R1"),
        new(0x3554, 0xF512, Transport.Nordic, "Chimera V2"),

        // Hitscan, Pulsar, HECATE (only the mouse ids: the HECATE G2 headset dongles use another protocol).
        new(0x3770, 0x0200, Transport.Nordic, "Hitscan Hyperlight"),
        new(0x3710, 0x5406, Transport.Nordic, "Pulsar XS-1 8K"),
        new(0x35BB, 0xD3FB, Transport.Nordic, "HECATE wireless mouse"),
        new(0x35BB, 0xD3FA, Transport.Nordic, "HECATE wireless mouse"),
        new(0x35BB, 0xD3FC, Transport.Nordic, "HECATE wireless mouse"),
        new(0x35BB, 0xD3FD, Transport.Nordic, "HECATE wireless mouse"),

        // G-Wolves Fenrir Asym, Zenith Pro, Cherry XTRFY.
        new(0x33E4, 0x3519, Transport.Nordic, "G-Wolves Fenrir Asym"),
        new(0x260D, 0x1114, Transport.Nordic, "Zenith Pro"),
        new(0x260D, 0x1143, Transport.Nordic, "Zenith Pro"),
        new(0x046A, 0x0330, Transport.Nordic, "Cherry XTRFY wireless mouse"),

        // ---- Added in 1.2.0 ----
        new(0x25A7, 0xFA4A, Transport.Areson, "ARDOR Gaming Renegade"),

        // Pulsar
        Linked(0x3554, 0xF508, "Pulsar X2 V2"),
        Linked(0x3554, 0xF509, "Pulsar X2 V2"),
        New(0x3554, 0xF507, "Pulsar X2 V2"),
        New(0x3710, 0x5502, "Pulsar wireless mouse"),
        New(0x3710, 0x3524, "Pulsar X2 CrazyLight Medium"),
        New(0x3710, 0x3414, "Pulsar X2 CrazyLight Mini"),
        New(0x3710, 0x3510, "Pulsar X2N CrazyLight"),

        // ATK / VXE. The first four receivers serve the whole range.
        Linked(0x373B, 0x101A, "ATK wireless mouse"),
        Linked(0x373B, 0x101B, "ATK wireless mouse"),
        Linked(0x373B, 0x10C9, "ATK wireless mouse"),
        New(0x373B, 0x12CC, "ATK wireless mouse"),
        New(0x373B, 0x1273, "VXE R1 Pro Max"),
        New(0x373B, 0x1272, "VXE R1 Pro"),
        New(0x373B, 0x104B, "VXE MAD R+"),
        New(0x373B, 0x129D, "ATK F1 V3"),
        New(0x373B, 0x11FE, "ATK A9 Ultra Max 2.0"),
        New(0x373B, 0x1017, "ATK X1 Pro Max"),
        New(0x373B, 0x1115, "ATK A9 Plus"),
        New(0x373B, 0x11E4, "ATK F1 Ultimate 2.0"),
        New(0x373B, 0x128E, "ATK A9 Mini+"),

        // LAMZU, Attack Shark, Cougar. F517 / F515 are shared with Scyrox and others.
        Linked(0x3554, 0xF50D, "LAMZU Atlantis"),
        New(0x3554, 0xF50F, "LAMZU Atlantis / Thorn"),
        Linked(0x3554, 0xF510, "LAMZU Thorn 4K"),
        Linked(0x3554, 0xF517, null),
        New(0x3554, 0xF515, null),
        New(0x3554, 0xFB44, "Attack Shark R11 Ultra"),
        New(0x3554, 0xFB43, "Attack Shark R11 Ultra"),
        Linked(0x3554, 0xF5DF, "Cougar Revenger Pro"),
        Linked(0x3554, 0xF5DC, "Cougar Revenger Pro"),
        New(0x3554, 0xF5DE, "Cougar Revenger Pro"),

        // Zaopin 4K / 8K receiver, also used by other brands.
        Linked(0x3554, 0xF527, null),
        // Cable of the Red Square Kiro, the Zaopin Z11 and others.
        New(0x3554, 0xF511, null),

        New(0x3554, 0xF5BC, "Dark Project ME5 Pro"),
        New(0x3554, 0xFB2D, "Dark Project ME5 Pro"),
        New(0x14A5, 0xC018, "iRocks M49R"),
        New(0x3554, 0xF53E, "INCOTT wireless mouse"),
        New(0x3554, 0xF53C, null),
        New(0x3554, 0xF59A, "ARDOR Gaming Impact Pro"),
        Linked(0x3554, 0xF52D, null),
        New(0x3554, 0xF520, "Teevolution Terra Pro"),
        New(0x3554, 0xF523, "Teevolution Terra Pro"),
        New(0x3554, 0xF5BB, "Teevolution Terra Pro"),
        New(0x3554, 0xF522, "Teevolution Terra Pro"),
        Linked(0x3554, 0xF548, "GravaStar Mercury M1 Pro"),
        Linked(0x3554, 0xF54B, "GravaStar Mercury X Pro"),
        New(0x3554, 0xF549, "GravaStar Mercury X Pro"),
        Linked(0x3554, 0xF575, "GravaStar wireless mouse"),
        Linked(0x3554, 0xF577, "GravaStar wireless mouse"),
        New(0x3554, 0xF576, "GravaStar wireless mouse"),
        New(0x3554, 0xF54F, "Redragon M916 Pro 4K"),
        New(0x3554, 0xF54C, "Redragon wireless mouse"),
        New(0x3554, 0xF55F, "Redragon wireless mouse"),
        New(0x3554, 0xF54D, "Redragon wireless mouse"),
        New(0x3554, 0xF54E, "Redragon wireless mouse"),
        New(0x3554, 0xFB08, "IO Aurora"),
        New(0x3554, 0xFB09, "IO Aurora"),
        Linked(0x3554, 0xF57C, "Kysona M600"),
        New(0x3554, 0xF57D, "Kysona M600"),
        Linked(0x3554, 0xFB5A, "Red Square Kiro"),
        New(0x379A, 0x3328, "HATOR Quasar 3"),
        New(0x379A, 0x0CEC, "HATOR Quasar 3"),
        New(0x379A, 0x3319, "HATOR Quasar 3"),
        New(0x3770, 0x0100, "Hitscan Hyperlight"),
        New(0x3770, 0x0300, "Hitscan Hyperlight"),
        New(0x260D, 0x1117, "Dareu A950 Pro Mg"),

        // VGN "DA" receivers. On the cable these mice report nothing, so their cable ids are not listed.
        Linked(0x3554, 0xFB56, "VGN Dragonfly F2"),
        Linked(0x3554, 0xFB49, "VGN Dragonfly F2 Ultra+"),
        New(0x3554, 0xF50B, "VGN wireless mouse"),
        New(0x3554, 0xFB4A, "VGN wireless mouse"),
        New(0x3554, 0xFB4B, "VGN wireless mouse"),
        New(0x3554, 0xFB50, "VGN wireless mouse"),
        New(0x3554, 0xFB52, "VGN wireless mouse"),
        New(0x3554, 0xFB54, "VGN wireless mouse"),
        New(0x3554, 0xFB58, "VGN wireless mouse"),
        New(0x391D, 0x102D, "VGN wireless mouse"),
        New(0x391D, 0x1039, "VGN wireless mouse"),
        New(0x391D, 0x1A05, "VGN wireless mouse"),
        New(0x391D, 0x1A1A, "VGN wireless mouse"),
        New(0x391D, 0x1A2F, "VGN wireless mouse"),
        New(0x391D, 0x1A30, "VGN wireless mouse"),
        New(0x391D, 0x1A31, "VGN wireless mouse"),
        New(0x391D, 0x1A32, "VGN wireless mouse"),
    ];

    public string Name => "GetPower (Compx/Areson/Nordic)";

    public bool CanHandle(HidReceiver receiver) => FindModel(receiver) is { } model && FindRequestCollection(receiver, model) is not null;

    public async Task<IReadOnlyList<HidBatteryReading>> ReadAsync(HidReceiver receiver, CancellationToken cancellationToken)
    {
        if (FindModel(receiver) is not { } model || FindRequestCollection(receiver, model) is not { } request)
            return [];

        var reading = model.Transport == Transport.Areson
            ? await ReadAresonAsync(receiver, request, cancellationToken)
            : await ReadNordicAsync(request, model.LinkFirst, cancellationToken);

        return reading is null ? [] : [reading with { Name = model.Name, Kind = DeviceKind.Mouse }];
    }

    // ---- Frames (public for tests) ----

    /// <summary>Builds the GetPower request, zero-padded to <paramref name="length"/> (≥ 17).</summary>
    public static byte[] BuildRequest(int length = FrameLength) => BuildRequest(GetPowerCommand, length);

    /// <summary>Builds a request without arguments for <paramref name="command"/>.</summary>
    public static byte[] BuildRequest(byte command, int length)
    {
        var frame = new byte[Math.Max(FrameLength, length)];
        frame[0] = RequestReportId;
        frame[1] = command;
        frame[FrameLength - 1] = ComputeChecksum(frame.AsSpan(0, FrameLength - 1));
        return frame;
    }

    /// <summary>Value of the last byte so that the 17-byte frame sums to 0x55.</summary>
    public static byte ComputeChecksum(ReadOnlySpan<byte> firstSixteen)
    {
        var sum = 0;
        foreach (var b in firstSixteen)
            sum += b;
        return unchecked((byte)(Checksum - sum));
    }

    public static bool HasValidChecksum(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < FrameLength)
            return false;
        var sum = 0;
        foreach (var b in frame[..FrameLength])
            sum += b;
        return (byte)sum == Checksum;
    }

    /// <summary>
    /// Parses an Areson reply: <c>09 04 00 …</c>, byte 6 = level 0–10, byte 7 = charging. A level of 0 on battery is the
    /// receiver answering for a mouse that is off.
    /// </summary>
    public static HidBatteryReading? ParseAresonReply(ReadOnlySpan<byte> frame)
    {
        if (!HasValidChecksum(frame) || frame[0] != AresonReplyReportId || frame[1] != GetPowerCommand || frame[2] != 0 || frame[6] > 10 ||
            (frame[6] == 0 && frame[7] == 0))
            return null;
        return new HidBatteryReading(frame[6] * 10, frame[7] != 0);
    }

    /// <summary>Parses a Nordic reply: <c>08 04 …</c>, byte 6 = percent (0 = asleep), byte 7 = cable connected.</summary>
    public static HidBatteryReading? ParseNordicReply(ReadOnlySpan<byte> frame)
    {
        if (!HasValidChecksum(frame) || frame[0] != RequestReportId || frame[1] != GetPowerCommand)
            return null;
        var percent = frame[6];
        if (percent is 0 or > 100)
            return null;
        var wired = frame[7] != 0;
        return new HidBatteryReading(percent, wired && percent < 100);
    }

    /// <summary>True / false for a reply to <see cref="LinkCommand"/> (mouse linked or not), null for any other frame.</summary>
    public static bool? ParseLinkReply(ReadOnlySpan<byte> frame) =>
        HasValidChecksum(frame) && frame[0] == RequestReportId && frame[1] == LinkCommand && frame[2] == 0 && frame[5] >= 1
            ? frame[6] != 0
            : null;

    // ---- Transports ----

    private static async Task<HidBatteryReading?> ReadAresonAsync(HidReceiver receiver, HidCollectionInfo request, CancellationToken ct)
    {
        var replyCollection = receiver.Find(0xFF01, 0x0000).FirstOrDefault(c => c.InputLength >= FrameLength);
        if (replyCollection is null)
            return null;

        using var reply = HidConnection.OpenForReports(replyCollection);
        using var feature = HidConnection.OpenForFeatures(request);
        if (reply is null || feature is null)
            return null;

        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (attempt > 0)
                await Task.Delay(200, ct);

            reply.FlushInput();
            if (!feature.SetFeature(BuildRequest(request.FeatureLength)))
                return null;

            var parsed = await ReadUntilAsync(reply, AresonTimeout, ParseAresonReply, ct);
            if (parsed is not null)
                return parsed;
        }

        return null;
    }

    private static async Task<HidBatteryReading?> ReadNordicAsync(HidCollectionInfo collection, bool linkFirst, CancellationToken ct)
    {
        using var connection = HidConnection.OpenForReports(collection);
        if (connection is null)
            return null;

        if (linkFirst)
        {
            var link = await GamingMouseHelpers.WriteReadAsync(connection, BuildRequest(LinkCommand, collection.OutputLength),
                NordicTimeout, f => ParseLinkReply(f) is not null, ct);
            // Without a usable answer the level is asked as on the other receivers.
            if (link is not null && ParseLinkReply(link) == false)
                return new HidBatteryReading(null); // mouse off or out of range
        }

        connection.FlushInput();
        if (!await connection.WriteAsync(BuildRequest(collection.OutputLength), ct))
            return null;

        return await ReadUntilAsync(connection, NordicTimeout, ParseNordicReply, ct);
    }

    private delegate HidBatteryReading? FrameParser(ReadOnlySpan<byte> frame);

    /// <summary>Reads input reports until one parses or the deadline passes (other traffic is ignored).</summary>
    private static async Task<HidBatteryReading?> ReadUntilAsync(HidConnection connection, TimeSpan timeout, FrameParser parse, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var frame = await connection.ReadAsync(deadline - DateTime.UtcNow, ct);
            if (frame is null)
                return null;
            if (parse(frame) is { } reading)
                return reading;
        }
        return null;
    }

    // ---- Matching ----

    private static Model? FindModel(HidReceiver receiver) =>
        Models.FirstOrDefault(m => m.VendorId == receiver.VendorId && m.ProductId == receiver.ProductId)
        ?? Models.FirstOrDefault(m => m.VendorId == receiver.VendorId && m.ProductId is null);

    private static HidCollectionInfo? FindRequestCollection(HidReceiver receiver, Model model) =>
        model.Transport == Transport.Areson
            ? receiver.Find(0xFF02, 0x0002).FirstOrDefault(c => c.FeatureLength >= FrameLength)
            : model.ExactReports
            ? receiver.Find(0xFF02, 0x0002).FirstOrDefault(c => c.OutputLength == FrameLength && c.InputLength == FrameLength)
            : receiver.Find(0xFF02, 0x0002).Concat(receiver.Find(0xFF04, 0x0002))
                .FirstOrDefault(c => c.OutputLength >= FrameLength && c.InputLength >= FrameLength);
}
