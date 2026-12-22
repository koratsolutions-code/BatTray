using System.Collections.Concurrent;
using BatTray.Core.Models;
using static BatTray.Core.Hid.HidNative;

namespace BatTray.Core.Hid.Protocols;

/// <summary>
/// Xenta receivers (VID 1D57) used by Attack Shark, Delux, Inphic, FURYCUBE, IO and MAMBASNAKE mice: receivers
/// 1D57:FA60 / FA65 (and FA61 for the Attack Shark X6 / R1), cables 1D57:FA55 / 2155 / 2126 / 212C / 2015 / FA71.
/// Passive: nothing is ever sent.
/// </summary>
/// <remarks>
/// <para>The receiver pushes input report 03 on usage page 000A every 2–4 s:
/// <c>03 [model] [40|41|43] [state] [level]</c>; state 1 = on battery, 2 and 3 = on external power (level frozen; 2 means
/// full on the models in <see cref="FullInState2"/>).
/// Every link-up starts with a false 100 %, so a level is only shown once two consecutive frames agree (the
/// previous frame is remembered between polls). The Attack Shark X6 / R1 reports its level in tens, and the sources do not
/// agree on whether its state byte is the charging state or the DPI stage, so only its level is used.
/// One FA65 variant has no page 000A and pushes the same report on FF00:0001.</para>
/// <para>Model 0x00 frames (ARDOR Fury V2 on FA60) use the tiered encoding of <see cref="ArdorFuryProtocol"/>. The collection is
/// push-only and opened read-only, so a vendor app holding it does not block the read.</para>
/// <para>Sources: github.com/AeonArcHQ/omarchy-delux-m900, github.com/qu1ncky/BatteryTray (XentaReceiverProvider)
/// and Inphic HUB's model table (hub.inphic.cn); cross-checked with BatteryHub's notes (Inphic model 73 and the
/// Attack Shark V6 frames were read from real receivers).</para>
/// </remarks>
public sealed class XentaProtocol : IHidBatteryProtocol
{
    public const ushort VendorId = 0x1D57;
    public const byte ReportId = 0x03;
    private const ushort ReceiverFa60 = 0xFA60;
    private const ushort ReceiverFa65 = 0xFA65;
    private const ushort ReceiverFa61 = 0xFA61;
    private const byte AttackSharkX6Code = 0x10;
    private static readonly HashSet<ushort> Cables = [0xFA55, 0x2155, 0x2126, 0x212C, 0x2015, 0xFA71];

    /// <param name="UnclearLow">It is not known whether a level of 1–10 means percent or tens, so none is shown.</param>
    public sealed record Model(byte Code, string Name, bool UnclearLow = false);

    public static IReadOnlyList<Model> Models { get; } =
    [
        new(0x73, "Inphic IN10R MAX"),
        new(0x74, "Inphic IN10 MAX"),
        new(0x41, "Inphic IN6"),
        new(0x92, "Inphic IN6 SE"),
        new(0x42, "Inphic IN9"),
        new(0x95, "Inphic IN9 Pro"),
        new(0x90, "Inphic IN9 Ultra"),
        new(0x93, "Inphic IN10"),
        new(0x99, "Inphic INX"),
        new(0x3D, "Delux M900 Mini"),
        new(0x20, "Delux M600 Pro"),
        new(0x30, "Delux M900 Pro"),
        new(0x50, "Delux M900 Pro"),
        new(0x55, "Attack Shark X11"),
        new(0x4E, "Attack Shark X3 Max"),
        new(0xE5, "Attack Shark V3 Pro"),
        new(0xEA, "Attack Shark V3"),
        new(0x24, "Attack Shark V6", UnclearLow: true),
        new(AttackSharkX6Code, "Attack Shark X6 / R1"),
        new(0x85, "Attack Shark X6", UnclearLow: true),
        new(0xB1, "Attack Shark X1"),
        new(0x4D, "Attack Shark X3"),
        new(0x01, "Attack Shark X3 Pro"),
        new(0x02, "Attack Shark X8 SE"),
        new(0x06, "Attack Shark X8 Plus"),
        new(0x08, "Attack Shark X8 Pro"),
        new(0x07, "Attack Shark X11 SE"),
        new(0xBE, "Attack Shark X11 Pro"),
        new(0x0E, "Attack Shark G3 Pro"),
        new(0xC2, "FURYCUBE F1"),
        new(0x05, "FURYCUBE F1 Pro / F3"),
        new(0x66, "FURYCUBE G3"),
        new(0xC3, "FURYCUBE G9"),
        new(0xC9, "FURYCUBE G9 Pro"),
        new(0x77, "FURYCUBE G11"),
        new(0x9F, "FURYCUBE G13S"),
        new(0x47, "IO Nova SE"),
        new(0xBC, "MAMBASNAKE M3"),
    ];

    /// <summary>Models whose state 2 means "full"; on the others it only says that the mouse is on its cable or dock.</summary>
    private static readonly HashSet<byte> FullInState2 =
        [0x41, 0x42, 0x73, 0x74, 0x90, 0x92, 0x93, 0x95, 0x99, 0x07, 0x0E, 0x55];

    private static readonly HashSet<ushort> Products = [ReceiverFa60, ReceiverFa65, ReceiverFa61, .. Cables];
    private static readonly ConcurrentDictionary<string, byte[]> LastFrame = new();

    public string Name => "Xenta (passive)";

    public bool CanHandle(HidReceiver receiver) =>
        receiver.VendorId == VendorId && Products.Contains(receiver.ProductId) && FindCollection(receiver) is not null;

    public async Task<IReadOnlyList<HidBatteryReading>> ReadAsync(HidReceiver receiver, CancellationToken cancellationToken)
    {
        if (FindCollection(receiver) is not { } collection)
            return [];
        using var stream = OpenReadOnly(collection);
        if (stream is null)
            return [];

        LastFrame.TryGetValue(collection.Path, out var previous);
        byte[]? last = null;
        var agreed = false;
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(4);
        while (!agreed && deadline - DateTime.UtcNow is var left && left > TimeSpan.Zero)
        {
            var frame = await ReadAsync(stream, collection.InputLength, left, cancellationToken);
            if (frame is null)
                break;
            var ardor = receiver.ProductId == ReceiverFa60 && ArdorFuryProtocol.ParseReport(frame) is not null;
            if (!ardor && (!IsStatusFrame(frame) || (receiver.ProductId == ReceiverFa61 && frame[1] != AttackSharkX6Code)))
                continue;
            var current = frame[..5];
            if (ardor)
                current[4] = 0; // not part of the level
            agreed = previous is not null && previous.AsSpan().SequenceEqual(current);
            previous = current;
            last = current;
        }
        if (last is null)
            return [];
        LastFrame[collection.Path] = last;
        if (last[1] == 0x00)
        {
            return agreed && ArdorFuryProtocol.ParseReport(last) is { } tier
                ? [new HidBatteryReading(tier, null, ArdorFuryProtocol.ModelName, DeviceKind.Mouse)]
                : [];
        }

        var cable = Cables.Contains(receiver.ProductId);
        return Decode(last, agreed, cable, receiver.ProductId == ReceiverFa65) is { } reading ? [reading] : [];
    }

    /// <summary>True for a status frame of a supported model encoding (report 03, event 40, 41 or 43, model ≠ 0).</summary>
    public static bool IsStatusFrame(ReadOnlySpan<byte> frame) =>
        frame.Length >= 5 && frame[0] == ReportId && frame[2] is 0x40 or 0x41 or 0x43 && frame[1] != 0x00;

    /// <summary>
    /// Turns the latest status frame into a reading. <paramref name="agreed"/>: the frame equals the one before it.
    /// <paramref name="fa65"/>: the frame came from the FA65 receiver (Delux M900 Pro rules for models 30 / 50).
    /// </summary>
    public static HidBatteryReading? Decode(ReadOnlySpan<byte> frame, bool agreed, bool cable, bool fa65)
    {
        if (!IsStatusFrame(frame))
            return null;
        var code = frame[1];
        var state = frame[3];
        var level = frame[4];
        var model = Models.FirstOrDefault(m => m.Code == code);
        var name = model?.Name;

        if (fa65 && code is 0x30 or 0x50)
        {
            return state switch
            {
                0x02 => new HidBatteryReading(100, null, name, DeviceKind.Mouse),
                0x03 => new HidBatteryReading(level <= 100 ? level : null, true, name, DeviceKind.Mouse),
                0x01 when agreed && level is >= 1 and <= 100 => new HidBatteryReading(level, false, name, DeviceKind.Mouse),
                _ => new HidBatteryReading(null, null, name, DeviceKind.Mouse),
            };
        }

        if (code == AttackSharkX6Code && !cable)
        {
            int? tens = agreed && level is >= 1 and <= 10 ? level * 10 : null;
            return new HidBatteryReading(tens, state == 0x01 ? false : null, name, DeviceKind.Mouse);
        }

        if (cable || state is 0x02 or 0x03)
        {
            // On external power the level is frozen; only "full" on the receiver is a usable figure.
            int? percent = state == 0x02 && !cable && FullInState2.Contains(code) ? 100 : null;
            return new HidBatteryReading(percent, true, name, DeviceKind.Mouse);
        }

        if (!agreed)
            return new HidBatteryReading(null, null, name, DeviceKind.Mouse);
        var lowest = model is { UnclearLow: true } ? 11 : 1;
        return new HidBatteryReading(state == 0x01 && level >= lowest && level <= 100 ? level : null, false, name, DeviceKind.Mouse);
    }

    private static FileStream? OpenReadOnly(HidCollectionInfo collection)
    {
        var handle = CreateFile(collection.Path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero,
            OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            return null;
        }
        return new FileStream(handle, FileAccess.Read, bufferSize: 0, isAsync: true);
    }

    private static async Task<byte[]?> ReadAsync(FileStream stream, int length, TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        var buffer = new byte[Math.Max(1, length)];
        try
        {
            var read = await stream.ReadAsync(buffer, cts.Token);
            return read > 0 ? buffer[..read] : null;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static HidCollectionInfo? FindCollection(HidReceiver receiver) =>
        receiver.Collections.FirstOrDefault(c => c.UsagePage == 0x000A && c.InputLength >= 5)
        ?? (receiver.ProductId == ReceiverFa65
            ? receiver.Collections.FirstOrDefault(c => c.Is(0xFF00, 0x0001) && c.InputLength >= 5)
            : null);
}
