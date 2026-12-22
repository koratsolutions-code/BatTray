using BatTray.Core.Models;

namespace BatTray.Core.Hid.Protocols;

/// <summary>
/// Corsair wireless peripherals (VID 0x1B1C):
/// <list type="bullet">
///   <item><b>Legacy Void / HS headsets</b>: output report <c>C9 64</c>; reply report 0x64 with the
///         percentage in bits 0–6 of byte 2 and a status in byte 4.</item>
///   <item><b>Bragi</b> (newer mice, keyboards, Slipstream receivers, headsets): GET property 0x0F
///         (battery, 0–1000), 0x10 (charge state) and 0x12 (paired product id) on the vendor collection.
///         Only GET (0x02) is used; the device is never switched into software mode.</item>
///   <item><b>Compx</b> mice (Sabre V2 Pro Ultralight, MG and CF): 17-byte report 0x08 on FF02:0002, command 0x03
///         (link state) and 0x04 (battery), additive checksum.</item>
/// </list>
/// </summary>
/// <remarks>
/// Sources: github.com/Sapd/HeadsetControl (Void family), OpenRGB's Corsair Bragi notes (properties),
/// github.com/HeyOkay/HaloBattery (Compx framing). Cross-checked with BatteryHub's notes.
/// </remarks>
public sealed class CorsairProtocol : IHidBatteryProtocol
{
    public const ushort CorsairVendorId = 0x1B1C;

    private const byte BragiGet = 0x02;
    private const byte PropertyBattery = 0x0F;
    private const byte PropertyBatteryStatus = 0x10;
    private const byte PropertyProductId = 0x12;
    private const byte PropertyFirmware = 0x13;
    private const byte TargetSelf = 0x08;
    private const byte TargetFirstPaired = 0x09;

    /// <summary>Paired-device targets behind a receiver, then the device itself.</summary>
    private static readonly byte[] BragiTargets = [TargetFirstPaired, 0x0A, 0x0B];

    private const byte CompxReport = 0x08;
    private const byte CompxCommandLink = 0x03;
    private const byte CompxCommandBattery = 0x04;
    private const int CompxLength = 17;

    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(500);

    private static readonly HashSet<ushort> LegacyHeadsets =
    [
        0x0A14, 0x0A16, 0x0A17, 0x0A1A, 0x0A1D, 0x0A2B, 0x0A38, 0x0A4F, 0x0A51, 0x0A52,
        0x0A55, 0x0A56, 0x0A75, 0x1B23, 0x1B27, 0x1B29, 0x1B2A, 0x1B1C,
    ];

    /// <summary>Bragi products whose vendor collection is not on usage page 0xFF42.</summary>
    private static readonly HashSet<ushort> KnownBragiProducts = [0x2A08, 0x2A02, 0x0A97, 0x0A64, 0x0A62, 0x0A3E, 0x0A3D, 0x2B00];

    /// <summary>
    /// Receivers of the second-generation headsets (Void v2, Virtuoso Max, HS80 Max and their Xbox versions): they
    /// hold one headset and use the prefixed framing.
    /// </summary>
    private static readonly HashSet<ushort> SecondGenerationHeadsets =
        [0x2A08, 0x2A02, 0x0A97, 0x2A1A, 0x2A0F, 0x2A03, 0x2A0C, 0x2A12, 0x2A05];

    /// <summary>
    /// Second-generation receivers that are first asked for the receiver's firmware and both product ids, as
    /// HeadsetControl does to reach the headset without switching it into software mode.
    /// </summary>
    private static readonly HashSet<ushort> WakeFirstReceivers = [0x2A08, 0x2A02, 0x0A97];

    /// <summary>Compx-protocol mice.</summary>
    private static readonly Dictionary<ushort, string> CompxMice = new()
    {
        [0x2B2A] = "Corsair Sabre V2 Pro Ultralight",
        [0x2B28] = "Corsair Sabre V2 Pro Ultralight",
        [0x2B34] = "Corsair Sabre V2 Pro MG",
        [0x2B29] = "Corsair Sabre V2 Pro MG",
        [0x2B35] = "Corsair Sabre V2 Pro CF",
        [0x2B25] = "Corsair Sabre V2 Pro CF",
    };

    /// <summary>Compx mice on their USB cable: there is no radio link to ask about.</summary>
    private static readonly HashSet<ushort> CompxCables = [0x2B28, 0x2B29, 0x2B25];

    /// <summary>Devices recognised behind a receiver by the product id they report (property 0x12).</summary>
    private static readonly Dictionary<ushort, (string Name, DeviceKind Kind)> PairedProducts = new()
    {
        [0x1B7E] = ("Corsair Dark Core RGB Pro SE", DeviceKind.Mouse),
    };

    public string Name => "Corsair";

    public bool CanHandle(HidReceiver receiver) =>
        receiver.VendorId == CorsairVendorId &&
        (FindLegacy(receiver) is not null || FindCompx(receiver) is not null || FindBragi(receiver) is not null);

    public async Task<IReadOnlyList<HidBatteryReading>> ReadAsync(HidReceiver receiver, CancellationToken cancellationToken)
    {
        if (FindLegacy(receiver) is { } legacy)
        {
            var reply = await HidTransact.WriteReadAsync(legacy, [0xC9, 0x64], f => f.Length >= 5 && f[0] == 0x64, Timeout, cancellationToken);
            return reply is not null && ParseLegacy(reply) is { } reading
                ? [reading with { Kind = DeviceKind.Headset }]
                : [];
        }

        if (FindCompx(receiver) is { } compx)
            return await ReadCompxAsync(receiver, compx, cancellationToken);

        if (FindBragi(receiver) is { } bragi)
            return await ReadBragiAsync(receiver, bragi, cancellationToken);

        return [];
    }

    // ---- Bragi ----

    private static async Task<IReadOnlyList<HidBatteryReading>> ReadBragiAsync(HidReceiver receiver, HidCollectionInfo bragi, CancellationToken ct)
    {
        var secondGeneration = SecondGenerationHeadsets.Contains(receiver.ProductId);
        var channel = new BragiChannel(bragi, prefixedFirst: secondGeneration);
        if (WakeFirstReceivers.Contains(receiver.ProductId))
        {
            await channel.GetAsync(TargetSelf, PropertyFirmware, ct);
            await channel.GetAsync(TargetSelf, PropertyProductId, ct);
            await channel.GetAsync(TargetFirstPaired, PropertyProductId, ct);
        }

        var results = new List<HidBatteryReading>();
        foreach (var target in secondGeneration ? [TargetFirstPaired] : BragiTargets)
        {
            if (await ReadBragiTargetAsync(receiver, channel, target, ct) is { } reading)
                results.Add(reading with { SubId = target.ToString("X2") });
        }

        // Nothing paired answered: the device itself (wired, Bluetooth, or a headset with a built-in link).
        if (results.Count == 0 && await ReadBragiTargetAsync(receiver, channel, TargetSelf, ct) is { } self)
            results.Add(self);
        return results;
    }

    private static async Task<HidBatteryReading?> ReadBragiTargetAsync(HidReceiver receiver, BragiChannel channel, byte target, CancellationToken ct)
    {
        int? level = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            level = await channel.GetAsync(target, PropertyBattery, ct);
            if (level is null || IsPlausibleLevel(level.Value))
                break;
        }
        if (level is not { } value || !IsPlausibleLevel(value))
            return null;

        var status = await channel.GetAsync(target, PropertyBatteryStatus, ct);
        var reading = new HidBatteryReading((int)Math.Round(value / 10.0), ParseChargeState(status));

        DeviceKind? kind = null;
        string? name = null;
        if (target != TargetSelf && await channel.GetAsync(target, PropertyProductId, ct) is { } pairedPid)
            (name, kind) = DescribePairedProduct((ushort)pairedPid);
        if (kind is null && ((receiver.ProductId >> 8) == 0x0A || SecondGenerationHeadsets.Contains(receiver.ProductId)))
            kind = DeviceKind.Headset; // Corsair headsets and their receivers mostly use 0x0Axx product ids
        return reading with { Name = name, Kind = kind };
    }

    /// <summary>
    /// True for a level in tenths of a percent that can be shown. A reply does not say which property it answers and
    /// every program sees all of them, so values under 1 % are most likely the answer to another program (1 and 2 are
    /// common states), and 0 is what a device reports while it wakes up.
    /// </summary>
    public static bool IsPlausibleLevel(int tenths) => tenths is >= 10 and <= 1000;

    /// <summary>Charge state: 0 and 2 = on battery, 1 = charging, 3 = full on the charger; anything else is no charge state.</summary>
    public static bool? ParseChargeState(int? state) => state switch
    {
        1 or 3 => true,
        0 or 2 => false,
        _ => null,
    };

    /// <summary>Maps the product id a receiver reports for its paired device (property 0x12) to a name and kind.</summary>
    public static (string? Name, DeviceKind? Kind) DescribePairedProduct(ushort productId)
    {
        if (PairedProducts.TryGetValue(productId, out var known))
            return (known.Name, known.Kind);
        return (productId >> 8) == 0x0A ? (null, DeviceKind.Headset) : (null, null);
    }

    /// <summary>GET exchanges with one Bragi collection; the framing that returned a value is kept for the rest of the poll.</summary>
    private sealed class BragiChannel(HidCollectionInfo collection, bool prefixedFirst)
    {
        private bool? _prefixed;

        public async Task<int?> GetAsync(byte target, byte property, CancellationToken ct)
        {
            // Numbered (64-byte) collections use report 0x02 and have no other framing.
            if (collection.OutputLength == 64)
                return (await PlainAsync(0x02, target, property, ct)).Value;

            foreach (var prefixed in _prefixed is { } known ? [known] : new[] { prefixedFirst, !prefixedFirst })
            {
                // Unnumbered collections take report id 0 first; some firmware also wants the 0x02 prefix after it.
                var (answered, value) = prefixed
                    ? await PrefixedAsync(target, property, ct)
                    : await PlainAsync(0x00, target, property, ct);
                if (value is not null)
                    _prefixed = prefixed;
                if (answered)
                    return value;
            }
            return null;
        }

        private async Task<(bool Answered, int? Value)> PlainAsync(byte reportId, byte target, byte property, CancellationToken ct)
        {
            // Any echo ends the wait, so an error status ("no such property / device") does not cost the full timeout.
            var reply = await HidTransact.WriteReadAsync(collection, [reportId, target, BragiGet, property],
                f => BragiStatus(f, target) is not null, Timeout, ct);
            return reply is null ? (false, null) : (true, ParseBragiValue(reply, target));
        }

        private async Task<(bool Answered, int? Value)> PrefixedAsync(byte target, byte property, CancellationToken ct)
        {
            var reply = await HidTransact.WriteReadAsync(collection, BuildPrefixedRequest(target, property),
                f => ParseBragiPrefixedReply(f, target) is not null, Timeout, ct);
            return reply is null ? (false, null) : (true, ParseBragiPrefixedReply(reply, target));
        }
    }

    /// <summary>Prefixed GET on an unnumbered collection: <c>00 02 &lt;target&gt; 02 &lt;property&gt;</c>.</summary>
    public static byte[] BuildPrefixedRequest(byte target, byte property) => [0x00, 0x02, target, BragiGet, property];

    /// <summary>
    /// Prefixed reply on an unnumbered collection: <c>00 01 &lt;source&gt; 02 &lt;status&gt; &lt;value LE&gt;</c> (some
    /// firmware repeats the request's 02 instead of 01), where the source is the target's slot: 0 for the device itself
    /// (target 0x08), 1–3 for paired devices (0x09–0x0B). Returns null on any mismatch.
    /// </summary>
    public static int? ParseBragiPrefixedReply(ReadOnlySpan<byte> f, byte target)
    {
        if (f.Length < 8 || f[0] != 0x00 || f[1] is not (0x01 or 0x02) || f[3] != BragiGet || f[4] != 0x00)
            return null;
        return f[2] == (target & 0x07) ? f[5] | (f[6] << 8) : null;
    }

    /// <summary>
    /// Reply to a GET sent to <paramref name="target"/>: <c>&lt;report id&gt; &lt;source&gt; 02 &lt;status&gt; &lt;value LE&gt;</c>.
    /// Returns the value, or null when the status is not 0 or the frame is no reply of that target.
    /// </summary>
    public static int? ParseBragiValue(ReadOnlySpan<byte> f, byte target) =>
        BragiStatus(f, target) is 0 ? f[4] | (f[5] << 8) : null;

    /// <summary>
    /// Status byte of a reply (0 = ok, 5 = unsupported…), or null when the frame is no reply of <paramref name="target"/>.
    /// The source is the target's slot (its low three bits); ckb-next only compares those, so the whole address counts too.
    /// </summary>
    public static byte? BragiStatus(ReadOnlySpan<byte> f, byte target) =>
        f.Length >= 6 && f[2] == BragiGet && (f[1] == (target & 0x07) || f[1] == target) ? f[3] : null;

    // ---- Legacy Void ----

    /// <summary>Legacy reply: [0]=0x64, [2] bits 0–6 = %, [4] status (0 off, 1 normal, 2 low, 4/5 charging).</summary>
    public static HidBatteryReading? ParseLegacy(ReadOnlySpan<byte> f)
    {
        if (f.Length < 5 || f[0] != 0x64 || f[4] is not (1 or 2 or 4 or 5))
            return null;
        var percent = f[2] & 0x7F;
        return percent > 100 ? null : new HidBatteryReading(percent, f[4] is 4 or 5);
    }

    // ---- Compx ----

    private static async Task<IReadOnlyList<HidBatteryReading>> ReadCompxAsync(HidReceiver receiver, HidCollectionInfo collection, CancellationToken ct)
    {
        if (!CompxCables.Contains(receiver.ProductId))
        {
            var link = await CompxQueryAsync(collection, CompxCommandLink, ct);
            if (link is not null && link[6] == 0)
                return []; // receiver reports the mouse offline
        }

        // Some firmware does not implement the link query: the battery query decides.
        var battery = await CompxQueryAsync(collection, CompxCommandBattery, ct);
        return battery is not null && ParseCompxBattery(battery) is { } reading
            ? [reading with { Name = CompxMice[receiver.ProductId], Kind = DeviceKind.Mouse }]
            : [];
    }

    private static Task<byte[]?> CompxQueryAsync(HidCollectionInfo collection, byte command, CancellationToken ct) =>
        HidTransact.WriteReadAsync(collection, BuildCompxRequest(command), f => IsCompxReply(f, command), Timeout, ct);

    /// <summary>Compx request: report 0x08, command, zero payload, byte 16 = 0x55 − sum(bytes 0..15).</summary>
    public static byte[] BuildCompxRequest(byte command)
    {
        var frame = new byte[CompxLength];
        frame[0] = CompxReport;
        frame[1] = command;
        frame[16] = CompxChecksum(frame);
        return frame;
    }

    public static byte CompxChecksum(ReadOnlySpan<byte> frame)
    {
        var sum = 0;
        for (var i = 0; i < 16; i++)
            sum += frame[i];
        return (byte)(0x55 - sum);
    }

    public static bool IsCompxReply(ReadOnlySpan<byte> f, byte command) =>
        f.Length >= CompxLength && f[0] == CompxReport && f[1] == command && f[16] == CompxChecksum(f);

    /// <summary>
    /// Compx battery reply: [2] = 0 when accepted, [6] = %, [7] ≠ 0 charging, [8..9] = millivolts. 0 % on battery is the
    /// receiver answering for a mouse that is off.
    /// </summary>
    public static HidBatteryReading? ParseCompxBattery(ReadOnlySpan<byte> f) =>
        IsCompxReply(f, CompxCommandBattery) && f[2] == 0 && f[6] <= 100 && (f[6] > 0 || f[7] != 0)
            ? new HidBatteryReading(f[6], f[7] != 0)
            : null;

    // ---- Collections ----

    private static HidCollectionInfo? FindLegacy(HidReceiver receiver) =>
        LegacyHeadsets.Contains(receiver.ProductId)
            ? HidTransact.FindInterface(receiver, 3, 0xFFC5) ??
              receiver.Collections.FirstOrDefault(c => c.UsagePage is 0xFFC5 or 0xFF00 && c.OutputLength > 0 && c.InputLength >= 5)
            : null;

    private static HidCollectionInfo? FindCompx(HidReceiver receiver) =>
        CompxMice.ContainsKey(receiver.ProductId)
            ? receiver.Collections.FirstOrDefault(c => c.Is(0xFF02, 0x0002) && c.OutputLength >= CompxLength && c.InputLength >= CompxLength)
            : null;

    private static HidCollectionInfo? FindBragi(HidReceiver receiver)
    {
        if (CompxMice.ContainsKey(receiver.ProductId) || LegacyHeadsets.Contains(receiver.ProductId))
            return null;
        var known = KnownBragiProducts.Contains(receiver.ProductId);
        return receiver.Collections.FirstOrDefault(c => c.UsagePage == 0xFF42 && c.OutputLength >= 64 && c.InputLength > 0)
               ?? (known
                   ? receiver.Collections.FirstOrDefault(c =>
                       (c.UsagePage >= 0xFF00 || c.InterfaceNumber == 4) &&
                       c.OutputLength is 64 or 65 && c.InputLength is 64 or 65)
                   : null);
    }
}
