using BatTray.Core.Models;

namespace BatTray.Core.Hid.Protocols;

/// <summary>
/// Mice on the "BeiYing" firmware (VID 372E): EWEADN S7 / S9 series, IPI PIAO, Royal Kludge M3 and MACHENIKE L9 X1, on
/// their 2.4 GHz receiver or USB cable.
/// </summary>
/// <remarks>
/// 64-byte feature report 03 on FF00:0001. Request: <c>03 [sum] 50 00 [seq] [cmd] [sub] 00 …</c>, where [sum] is the low
/// byte of the sum of bytes 2–63. Reply (read with GetFeature ~100 ms later, up to three times):
/// <c>03 50 [ack] [len] [seq] [sub] [data…]</c>, ack 0 = OK, data from byte 6. PIAO mice count the length from byte 1 and
/// a sleeping mouse gives the short frame <c>03 00 02 00 00</c>, which is ignored. The sequence number is 0, or 2 on the
/// RK M3 and the L9 X1, whose reply also has byte 5 = 1. Two read commands only:
/// <c>47 00</c> (wireless link check, data[0] ≠ 0 when the mouse is linked; EWEADN and PIAO receivers only) and <c>4F 81</c> (device basics,
/// data[0] bit 7 = charging, bits 0–6 = percent). Source: EWEADN's official web driver (new-hub.eweadn.cn,
/// "beiying" mouse SDK), cross-checked with BatteryHub's notes, which report the receivers 1026 and 1019
/// as tested on hardware, and HaloBattery's (PIAO 1014 / 1015). Other 372E products (AULA keyboards) are not matched.
/// </remarks>
public sealed class EweadnProtocol : IHidBatteryProtocol
{
    public const ushort VendorId = 0x372E;
    public const int ReportLength = 64;
    public const byte ReportId = 0x03;

    /// <summary>Sequence number the RK M3 and the MACHENIKE L9 X1 want in every request.</summary>
    public const byte RkSequence = 0x02;

    /// <param name="AsksLink">Receiver that must first say that the mouse is linked.</param>
    private sealed record Model(string Name, bool AsksLink, byte Sequence = 0);

    private static readonly Dictionary<ushort, Model> Models = new()
    {
        [0x103D] = new("EWEADN wireless mouse", AsksLink: true),
        [0x1026] = new("EWEADN wireless mouse", AsksLink: true),
        [0x1033] = new("EWEADN wireless mouse", AsksLink: true),
        [0x1055] = new("EWEADN wireless mouse", AsksLink: true),
        [0x1027] = new("EWEADN S9 Ultra", AsksLink: false),
        [0x1029] = new("EWEADN S9 wireless mouse", AsksLink: false),
        [0x105E] = new("EWEADN S9 wireless mouse", AsksLink: false),
        [0x108D] = new("EWEADN S9 wireless mouse", AsksLink: false),

        [0x1014] = new("IPI PIAO", AsksLink: true),
        [0x1015] = new("IPI PIAO", AsksLink: false),
        [0x1028] = new("IPI PIAO", AsksLink: false),
        [0x1056] = new("IPI PIAO", AsksLink: false),

        [0x1019] = new("Royal Kludge M3", AsksLink: false, RkSequence),
        [0x102A] = new("Royal Kludge M3", AsksLink: false, RkSequence),
        [0x101F] = new("MACHENIKE L9 X1", AsksLink: false, RkSequence),
        [0x1020] = new("MACHENIKE L9 X1", AsksLink: false, RkSequence),
        [0x104F] = new("MACHENIKE L9 X1", AsksLink: false, RkSequence),
    };

    public string Name => "EWEADN (BeiYing)";

    public bool CanHandle(HidReceiver receiver) =>
        receiver.VendorId == VendorId && Models.ContainsKey(receiver.ProductId) && FindCollection(receiver) is not null;

    public async Task<IReadOnlyList<HidBatteryReading>> ReadAsync(HidReceiver receiver, CancellationToken cancellationToken)
    {
        if (!Models.TryGetValue(receiver.ProductId, out var model) || FindCollection(receiver) is not { } collection)
            return [];
        using var connection = HidConnection.OpenForFeatures(collection);
        if (connection is null)
            return [];

        if (model.AsksLink)
        {
            var link = await QueryAsync(connection, 0x47, 0x00, model.Sequence, cancellationToken);
            if (link is null)
                return [];
            if (link[0] == 0x00)
                return [new HidBatteryReading(null, Name: model.Name, Kind: DeviceKind.Mouse)]; // mouse off or out of range
        }

        var basics = await QueryAsync(connection, 0x4F, 0x81, model.Sequence, cancellationToken);
        return basics is not null && ParseBasics(basics) is { } reading ? [reading with { Name = model.Name }] : [];
    }

    public static byte[] BuildRequest(byte command, byte sub, byte sequence = 0)
    {
        var request = new byte[ReportLength];
        request[0] = ReportId;
        request[2] = 0x50;
        request[4] = sequence;
        request[5] = command;
        request[6] = sub;
        var sum = 0;
        for (var i = 2; i < ReportLength; i++)
            sum += request[i];
        request[1] = (byte)sum;
        return request;
    }

    /// <summary>The data bytes of a successful single-packet reply (cut to the bytes received), or null.</summary>
    public static byte[]? ParseReply(ReadOnlySpan<byte> reply, byte sequence = 0)
    {
        if (reply.Length < 8 || reply[0] != ReportId || reply[1] != 0x50 || reply[2] != 0x00 || reply[4] != sequence ||
            (sequence == RkSequence && reply[5] != 0x01))
            return null;
        var length = reply[3];
        return length == 0 ? null : reply.Slice(6, Math.Min(length, reply.Length - 6)).ToArray();
    }

    /// <summary>Decodes the "device basics" data: bit 7 = charging, bits 0–6 = percent (0 on battery = no reading).</summary>
    public static HidBatteryReading? ParseBasics(ReadOnlySpan<byte> data)
    {
        if (data.Length < 1)
            return null;
        var level = data[0] & 0x7F;
        return data[0] == 0 || level > 100 ? null : new HidBatteryReading(level, (data[0] & 0x80) != 0, Kind: DeviceKind.Mouse);
    }

    private static async Task<byte[]?> QueryAsync(HidConnection connection, byte command, byte sub, byte sequence, CancellationToken ct)
    {
        var delay = TimeSpan.FromMilliseconds(sequence == RkSequence ? 200 : 100);
        var reply = await GamingMouseHelpers.FeatureQueryAsync(connection, BuildRequest(command, sub, sequence), ReportId, ReportLength,
            delay, 3, r => ParseReply(r, sequence) is not null, ct);
        return reply is null ? null : ParseReply(reply, sequence);
    }

    private static HidCollectionInfo? FindCollection(HidReceiver receiver) =>
        receiver.Collections.FirstOrDefault(c => c.Is(0xFF00, 0x0001) && c.FeatureLength == ReportLength);
}
