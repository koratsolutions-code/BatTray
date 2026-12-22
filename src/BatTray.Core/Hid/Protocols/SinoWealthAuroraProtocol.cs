using BatTray.Core.Models;

namespace BatTray.Core.Hid.Protocols;

/// <summary>
/// Sino Wealth based "Aurora" mice: Glorious Model O Wireless (258A:2022 receiver, 258A:2011 cable),
/// WLMouse (36A7), LAMZU (373E, 37B0), Arbiter Studio, Attack Shark R5 Ultra / R6 / R8, CRDRAKO KO-ONE and LunaFury
/// LUNA33 / TYPE33 (373E).
/// </summary>
/// <remarks>
/// A 65-byte feature report (report id 0) on the vendor collection: the request <c>00 00 00 02 02 00 83</c>
/// ("get battery/status") is sent with SetFeature and the reply read back with GetFeature.
/// Reply: byte 1 = 0xA1 when the mouse is reachable (0xA0 = no link), byte 4 = 0x02 and byte 6 = 0x83 echo the
/// request, byte 7 = 1 while charging, byte 8 = percent. Request byte 3 is the target: 2 = the mouse behind the
/// receiver; three cables only answer when asked as the device itself (0). Sources: ikajdan/glorious-indicator,
/// crian/ampere (Lamzu driver); the models added in 1.2.0 come from the notes of github.com/HeyOkay/HaloBattery and
/// github.com/qu1ncky/BatteryTray.
/// </remarks>
public sealed class SinoWealthAuroraProtocol : IHidBatteryProtocol
{
    public const int ReportLength = 65;
    private const byte Online = 0xA1;
    private const byte OnlineAlt = 0xA2; // WLMouse / Arbiter firmware
    private const byte Busy = 0xA0; // the mouse is waking up, or does not answer
    private const ushort GloriousWired = 0x2011;

    /// <summary>Cables (373E) that answer as the device itself: CRDRAKO KO-ONE, LunaFury LUNA33 and TYPE33.</summary>
    private static readonly HashSet<ushort> DirectCables = [0x006A, 0x0032, 0x0054];

    /// <summary>
    /// Exact receivers and cables. Vendor ids 373E / 37B0 are shared with products that speak other protocols
    /// (e.g. RAWM's Leviathan V4 GT on 373E), so no vendor-wide match is allowed.
    /// </summary>
    private static readonly HashSet<(ushort Vid, ushort Pid)> Devices =
    [
        (0x258A, 0x2022), // Glorious Model O Wireless receiver
        (0x258A, GloriousWired), // Glorious Model O Wireless on cable
        // WLMouse (cables, then receivers). Source: WLMouse's web configurator model table.
        (0x36A7, 0xA879),
        (0x36A7, 0xA884),
        (0x36A7, 0xA861),
        (0x36A7, 0xA866),
        (0x36A7, 0xA867),
        (0x36A7, 0xA871),
        (0x36A7, 0xA856),
        (0x36A7, 0xA860),
        (0x36A7, 0xA868),
        (0x36A7, 0xA870),
        (0x36A7, 0xA878),
        (0x36A7, 0xA880),
        (0x36A7, 0xA883),
        (0x36A7, 0xA885),
        // Arbiter Studio Akitsu (cables 0009/0038/0066, receivers 000A/0039/0067).
        (0x373E, 0x0009),
        (0x373E, 0x0038),
        (0x373E, 0x0066),
        (0x373E, 0x000A),
        (0x373E, 0x0039),
        (0x373E, 0x0067),
        // LAMZU, from LAMZU's own model list.
        (0x373E, 0x001C),
        (0x373E, 0x001D),
        (0x373E, 0x001E),
        (0x373E, 0x0016),
        (0x37B0, 0x001F),
        (0x37B0, 0x0005),
        (0x37B0, 0x000B),
        (0x37B0, 0x000C),
        (0x37B0, 0x001C),
        (0x37B0, 0x001E),
        (0x37B0, 0x0009),
        (0x37B0, 0x000F),
        (0x37B0, 0x0010),
        (0x37B0, 0x0011),
        (0x37B0, 0x0013),
        (0x37B0, 0x0015),
        (0x37B0, 0x0007),
        (0x37B0, 0x000D),
        (0x37B0, 0x000E),
        (0x37B0, 0x0017),
        (0x37B0, 0x0019),
        (0x37B0, 0x001B),
        (0x37B0, 0x0021),
        (0x37B0, 0x0003),
        (0x37B0, 0x0023),
        (0x37B0, 0x0030),
        (0x37B0, 0x0032),
        (0x37B0, 0x0040),
        (0x37B0, 0x0025),
        (0x37B0, 0x0027),
        (0x37B0, 0x0028),
        (0x37B0, 0x002B),
        (0x37B0, 0x002A),
        (0x37B0, 0x003E),
        (0x37B0, 0x003F),
        (0x37B0, 0x002C),
        (0x37B0, 0x0052),
        (0x37B0, 0x003A),
        (0x37B0, 0x003B),
        (0x37B0, 0x0044),
        (0x37B0, 0x003C),
        (0x37B0, 0x0050),
        (0x37B0, 0x0042),
        (0x37B0, 0x0056),
        (0x37B0, 0x0046),
        (0x37B0, 0x0054),
        // Added in 1.2.0. 36A7:A887 and A888 are left out: they are reported never to answer.
        (0x373E, 0x0047), // Attack Shark R5 Ultra: receiver, cable
        (0x373E, 0x0046),
        (0x373E, 0x0022), // Attack Shark R6
        (0x373E, 0x0021),
        (0x373E, 0x003B), // Attack Shark R8
        (0x373E, 0x003A),
        (0x373E, 0x006B), // CRDRAKO KO-ONE
        (0x373E, 0x006A),
        (0x373E, 0x0033), // LunaFury LUNA33
        (0x373E, 0x0032),
        (0x373E, 0x0084), // LunaFury TYPE33
        (0x373E, 0x0054),
        (0x37B0, 0x0048), // LAMZU receivers: Orbital 8K, then shared ones
        (0x37B0, 0x0001),
        (0x37B0, 0x002E),
        (0x37B0, 0x0036),
        (0x37B0, 0x0058), // LAMZU LX11 cable
        (0x37B0, 0x005A), // LAMZU Inca V2 cable
        (0x36A7, 0xA881), // WLMouse Beast X cables: Max, Mini Pro, Mini, V2
        (0x36A7, 0xA869),
        (0x36A7, 0xA886),
        (0x36A7, 0xA857),
        (0x36A7, 0xA863), // WLMouse Huan: receiver, cable, Huan M cable
        (0x36A7, 0xA864),
        (0x36A7, 0xA859),
        (0x36A7, 0xA872), // WLMouse Strider: receiver, cable
        (0x36A7, 0xA873),
        (0x36A7, 0xA875), // WLMouse Ying cable
        (0x36A7, 0xA882), // WLMouse shared 1K receiver
    ];

    public string Name => "Sino Wealth (Aurora)";

    public bool CanHandle(HidReceiver receiver) =>
        Devices.Contains((receiver.VendorId, receiver.ProductId)) &&
        FindCollection(receiver) is not null;

    public async Task<IReadOnlyList<HidBatteryReading>> ReadAsync(HidReceiver receiver, CancellationToken cancellationToken)
    {
        if (FindCollection(receiver) is not { } collection)
            return [];

        using var connection = HidConnection.OpenForFeatures(collection);
        if (connection is null)
            return [];

        var gloriousCable = receiver.ProductId == GloriousWired && receiver.VendorId == 0x258A;
        var request = BuildRequest(direct: receiver.VendorId == 0x373E && DirectCables.Contains(receiver.ProductId));

        var busy = false;

        // A sleeping mouse sometimes drops the first request: ask twice.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (!connection.SetFeature(request))
                return [];

            for (var read = 0; read < 6; read++)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(read == 0 ? 50 : 20), cancellationToken);
                var reply = new byte[ReportLength];
                if (!connection.GetFeature(reply))
                    return [];

                busy |= reply[1] == Busy;
                if (ParseReply(reply) is { } percent)
                {
                    var charging = gloriousCable || IsCharging(reply);
                    // 0 % away from the charger means the mouse has not measured its battery yet.
                    return [new HidBatteryReading(percent == 0 && !charging ? null : percent, charging, Kind: DeviceKind.Mouse)];
                }
            }
        }
        return busy ? [new HidBatteryReading(null)] : [];
    }

    /// <summary>The 65-byte "get battery/status" request (byte 0 = report id 0).</summary>
    /// <param name="direct">Ask the connected device itself instead of the mouse behind a receiver.</param>
    public static byte[] BuildRequest(bool direct = false)
    {
        var request = new byte[ReportLength];
        request[3] = direct ? (byte)0x00 : (byte)0x02;
        request[4] = 0x02; // length
        request[6] = 0x83; // get battery/status
        return request;
    }

    /// <summary>Percent from a reply (byte 0 = report id), or null when it is not an online status reply.</summary>
    public static int? ParseReply(ReadOnlySpan<byte> reply)
    {
        if (reply.Length < 9 || (reply[1] != Online && reply[1] != OnlineAlt) || reply[4] != 0x02 || reply[6] != 0x83)
            return null;
        return reply[8] <= 100 ? reply[8] : null;
    }

    /// <summary>The charging flag of a reply that <see cref="ParseReply"/> accepts.</summary>
    public static bool IsCharging(ReadOnlySpan<byte> reply) => reply.Length > 7 && reply[7] == 0x01;

    private static HidCollectionInfo? FindCollection(HidReceiver receiver) =>
        receiver.Collections
            .Where(c => c.FeatureLength == ReportLength && c.UsagePage >= 0xFF00)
            .OrderBy(c => c.Is(0xFFFF, 0x0000) ? 0 : 1)
            .FirstOrDefault();
}
