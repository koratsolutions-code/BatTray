using BatTray.Core.Models;

namespace BatTray.Core.Hid.Protocols;

/// <summary>VAXEE and ZYGEN wireless mice: 1K, 4K, 4K dual-track and 8K receivers, and each mouse on its USB cable.</summary>
/// <remarks>
/// 64-byte feature report 0x0E on the vendor collection FF05:0001. Read request: <c>0E A5 cmd 01 01</c> (byte 3 = 1
/// is the read flag; 2 would be a write and is never sent). After ~100 ms the reply is read back with GetFeature:
/// <c>0E A5 cmd xx 01 value</c>. Command 0x0B = battery in 5 % steps (0–20), 0x10 = charging (non-zero).
/// Source: github.com/stuffz/mouse-battery-monitor (docs/VAXEE.md); cross-checked with BatteryHub's notes, which
/// report the 4K and 8K receivers and the NP-01S V2 cable as tested on real hardware.
/// </remarks>
public sealed class VaxeeProtocol : IHidBatteryProtocol
{
    public const ushort VendorId = 0x3057;
    public const int ReportLength = 64;
    public const byte ReportId = 0x0E;
    public const byte BatteryCommand = 0x0B;
    public const byte ChargingCommand = 0x10;

    private static readonly Dictionary<ushort, string> Products = new()
    {
        // Receivers: they do not say which mouse is behind them.
        [0x0005] = "VAXEE wireless mouse",
        [0x1001] = "VAXEE wireless mouse",
        [0x1002] = "VAXEE wireless mouse",
        [0x2001] = "VAXEE wireless mouse",
        [0x2002] = "VAXEE 8K Wireless",

        // Cables
        [0x1003] = "VAXEE XE Wireless",
        [0x1004] = "ZYGEN NP-01S Wireless",
        [0x1005] = "VAXEE AX Wireless",
        [0x1006] = "ZYGEN NP-01 Wireless",
        [0x1007] = "VAXEE XE-S Wireless",
        [0x1008] = "VAXEE XE-S-L Wireless",
        [0x1009] = "VAXEE x NINJUTSO Sora Wireless",
        [0x1010] = "VAXEE E1 Wireless",
        [0x1011] = "ZYGEN NP-01S V2 Wireless",
        [0x1012] = "VAXEE XE V2 Wireless",
        [0x1013] = "ZYGEN NP-01S Ergo Wireless",
    };

    public string Name => "VAXEE";

    public bool CanHandle(HidReceiver receiver) =>
        receiver.VendorId == VendorId && Products.ContainsKey(receiver.ProductId) && FindCollection(receiver) is not null;

    public async Task<IReadOnlyList<HidBatteryReading>> ReadAsync(HidReceiver receiver, CancellationToken cancellationToken)
    {
        if (FindCollection(receiver) is not { } collection)
            return [];
        using var connection = HidConnection.OpenForFeatures(collection);
        if (connection is null)
            return [];

        int? level = null;
        for (var attempt = 0; attempt < 2 && level is null; attempt++)
        {
            var reply = await QueryAsync(connection, BatteryCommand, cancellationToken);
            if (reply is not null && ParseBattery(reply) is { } percent)
                level = percent;
        }
        if (level is null)
            return [];

        bool? charging = null;
        var chargeReply = await QueryAsync(connection, ChargingCommand, cancellationToken);
        if (chargeReply is not null && ParseValue(chargeReply, ChargingCommand) is { } flag)
            charging = flag != 0;

        return [new HidBatteryReading(level, charging, Products.GetValueOrDefault(receiver.ProductId), DeviceKind.Mouse)];
    }

    /// <summary>The 64-byte read request for <paramref name="command"/>.</summary>
    public static byte[] BuildRequest(byte command)
    {
        var request = new byte[ReportLength];
        request[0] = ReportId;
        request[1] = 0xA5;
        request[2] = command;
        request[3] = 0x01; // read
        request[4] = 0x01; // one data byte
        return request;
    }

    /// <summary>The data byte of a reply to <paramref name="command"/>, or null when the frame does not match.</summary>
    public static byte? ParseValue(ReadOnlySpan<byte> reply, byte command)
    {
        if (reply.Length < 6 || reply[0] != ReportId || reply[1] != 0xA5 || reply[2] != command || reply[4] != 0x01)
            return null;
        return reply[5];
    }

    /// <summary>Battery percent (5 % steps) from a battery reply, or null. 0 is also what the request itself reads like.</summary>
    public static int? ParseBattery(ReadOnlySpan<byte> reply) =>
        ParseValue(reply, BatteryCommand) is { } raw and >= 1 and <= 20 ? raw * 5 : null;

    private static Task<byte[]?> QueryAsync(HidConnection connection, byte command, CancellationToken ct) =>
        GamingMouseHelpers.FeatureQueryAsync(connection, BuildRequest(command), ReportId, ReportLength,
            TimeSpan.FromMilliseconds(100), 1, r => ParseValue(r, command) is not null, ct);

    private static HidCollectionInfo? FindCollection(HidReceiver receiver) =>
        receiver.Collections.FirstOrDefault(c => c.Is(0xFF05, 0x0001) && c.FeatureLength == ReportLength);
}
