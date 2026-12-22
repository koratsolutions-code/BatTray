using System.Collections.Concurrent;
using BatTray.Core.Hid;
using BatTray.Core.Hid.Protocols;
using BatTray.Core.Models;
using Windows.Devices.Enumeration;

namespace BatTray.Core.Providers;

/// <summary>
/// Reads the battery of USB wireless receivers (2.4 GHz dongles) through pluggable
/// <see cref="IHidBatteryProtocol"/> implementations. Receivers no protocol recognises are
/// recorded as unsupported (and never sent anything) so they can be reported and added later.
/// </summary>
public sealed class HidDongleBatteryProvider : IBatteryProvider, IDiagnosticsSource
{
    /// <summary>How long a reading is kept when the peripheral stops answering (it may just be asleep).</summary>
    private static readonly TimeSpan GracePeriod = TimeSpan.FromMinutes(30);

    private readonly IReadOnlyList<IHidBatteryProtocol> _protocols;
    private readonly TimeProvider _time;
    private readonly ConcurrentDictionary<string, Device> _lastGood = new();
    private readonly ConcurrentDictionary<string, byte> _loggedUnsupported = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly DeviceWatcher? _watcher;
    private volatile bool _watcherReady;
    private IReadOnlyList<HidReceiver> _lastReceivers = [];

    public HidDongleBatteryProvider(IEnumerable<IHidBatteryProtocol>? protocols = null, TimeProvider? timeProvider = null)
    {
        _protocols = protocols?.ToList() ?? DefaultProtocols();
        _time = timeProvider ?? TimeProvider.System;
        _watcher = CreateWatcher();
    }

    /// <summary>
    /// Every protocol, most specific first: a receiver goes to the first protocol whose <c>CanHandle</c> accepts it.
    /// Each protocol only claims exact VID:PID pairs (plus the collection shape it needs).
    /// </summary>
    public static IReadOnlyList<IHidBatteryProtocol> DefaultProtocols() =>
    [
        // Headsets on vendor ids shared with mice/keyboards: before the brand protocols.
        new AstroProtocol(),
        new RazerHeadsetProtocol(),

        // Major brands.
        new LogitechHidppProtocol(),
        new RazerProtocol(),
        new SteelSeriesProtocol(),
        new SteelSeriesNovaEliteProtocol(),
        new CorsairProtocol(),
        new HyperXProtocol(),
        new AudezeMaxwellProtocol(),
        new SonyInzoneProtocol(),

        // Chinese 2.4 GHz receiver families and keyboards.
        new SinoWealthAuroraProtocol(),
        new MonsGeekDongleProtocol(),
        new RongYuanReceiverProtocol(),
        new SemicoKeyboardProtocol(),
        new SonixDongleProtocol(),
        new ViaWirelessDongleProtocol(),
        new AulaKeyboardProtocol(),
        new AulaHeroProtocol(),
        new AulaSc580Protocol(),
        new RedragonEvisionProtocol(),
        new EvisionProtocol(),
        new DareuProtocol(),
        new RoyalKludgeMouseProtocol(),
        new NuPhyProtocol(),
        new KeychronProtocol(),
        new RapooProtocol(),
        new AjazzProtocol(),
        new AjazzAj139Protocol(),
        new MachenikeProtocol(),
        new NiceboyProtocol(),
        new DeluxM800Protocol(),
        new DarmosharkProtocol(),

        // MCHOSE: the model-specific protocols before the generic one.
        new MchoseG3Protocol(),
        new MchoseModernProtocol(),
        new MchoseKeyboardProtocol(),
        new MchoseHeadsetProtocol(),
        new MchoseProtocol(),
        new MchoseA5Protocol(),

        // Gaming mice. ATK Nano before GetPower (same vendor id).
        new AtkNanoDongleProtocol(),
        new PulsarSonixProtocol(),
        new VgnZhouProtocol(),
        new ScyroxV12Protocol(),
        new EndgameGearProtocol(),
        new NinjaForceProtocol(),
        new DarkrimProtocol(),
        new GetPowerProtocol(),
        new GloriousFamilyProtocol(),
        new VaxeeProtocol(),
        new FinalmouseProtocol(),
        new ZowieProtocol(),
        new RogProtocol(),
        new MsiMouseProtocol(),
        new CoolerMasterProtocol(),
        new AlienwareHeadsetProtocol(),
        new EweadnProtocol(),
        new FantechProtocol(),
        new MotospeedProtocol(),
        new XentaProtocol(),
        new IncottProtocol(),

        // Controllers and other audio.
        new SwitchProProtocol(),
        new EightBitDoProtocol(),
        new GameSirProtocol(),
        new FlydigiProtocol(),
        new SteamControllerProtocol(),
        new BeitongProtocol(),
        new JabraGnpProtocol(),
        new JblQuantumProtocol(),
        new AirohaRaceDongleProtocol(),
        new MaonoProtocol(),
        new MoondropProtocol(),
        new NzxtProtocol(),
        new FractalProtocol(),

        // Last: the standard HID battery usage, for any device not claimed above.
        new StandardHidBatteryProtocol(),
    ];

    public string Name => "USB receiver";

    public event EventHandler? Changed;

    public async Task<IReadOnlyList<Device>> GetDevicesAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var receivers = await Task.Run(HidEnumerator.EnumerateUsbReceivers, cancellationToken);
            foreach (var removed in _lastReceivers.Where(old => receivers.All(r => r.Id != old.Id)))
            {
                foreach (var protocol in _protocols)
                    protocol.ReceiverRemoved(removed.Id);
            }
            _lastReceivers = receivers;

            var now = _time.GetUtcNow();
            var result = new List<Device>();

            foreach (var receiver in receivers)
            {
                var protocol = _protocols.FirstOrDefault(p => SafeCanHandle(p, receiver));
                if (protocol is null)
                {
                    LogUnsupportedOnce(receiver);
                    continue;
                }

                IReadOnlyList<HidBatteryReading> readings = [];
                try
                {
                    readings = await Task.Run(() => protocol.ReadAsync(receiver, cancellationToken), cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    CoreDiagnostics.Write($"[{Name}] {protocol.Name} failed on {receiver}: {ex.Message}");
                }

                var answered = new HashSet<string>();
                foreach (var reading in readings)
                {
                    if (reading.Percent is not { } percent)
                        continue;

                    var id = reading.SubId is null ? receiver.Id : $"{receiver.Id}:{reading.SubId}";
                    var name = reading.Name ?? receiver.DisplayName;
                    var kind = reading.Kind ?? DeviceKindClassifier.Resolve(receiver.InferKind(), name);
                    var device = new Device(id, name, kind, percent, now, $"{Name} · {protocol.Name}", reading.Charging);
                    _lastGood[id] = device;
                    answered.Add(id);
                    result.Add(device);
                }

                // Peripherals that did not answer may just be asleep: keep their last level for a while.
                foreach (var (id, last) in _lastGood)
                {
                    if (!answered.Contains(id) && BelongsTo(id, receiver) && now - last.LastUpdated < GracePeriod)
                        result.Add(last);
                }
            }

            foreach (var gone in _lastGood.Keys.Where(k => !receivers.Any(r => BelongsTo(k, r))).ToList())
                _lastGood.TryRemove(gone, out _);

            return MergeTwins(result);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Receivers found in the last scan that no protocol can read (candidates for a usage estimate).</summary>
    public IReadOnlyList<HidReceiver> ReceiversWithoutProtocol =>
        _lastReceivers.Where(r => !_protocols.Any(p => SafeCanHandle(p, r))).ToList();

    public IReadOnlyList<string> DescribeDevices()
    {
        var lines = new List<string>();
        foreach (var receiver in _lastReceivers)
        {
            var protocol = _protocols.FirstOrDefault(p => SafeCanHandle(p, receiver));
            lines.Add($"{receiver} mfr='{receiver.Manufacturer}' product='{receiver.Product}' kind={receiver.InferKind()} " +
                      $"protocol={(protocol?.Name ?? "UNSUPPORTED")}");
            foreach (var c in receiver.Collections)
            {
                var caps = c.ValueCaps
                    .Where(v => v.UsagePage is 0x06 or 0x84 or 0x85 or >= 0xFF00)
                    .Select(v => $"{v.Type} {v.UsagePage:X4}/{v.Usage:X4} id={v.ReportId}");
                lines.Add($"    {c}{(caps.Any() ? " | " + string.Join(", ", caps) : string.Empty)}");
            }
        }
        return lines;
    }

    private void LogUnsupportedOnce(HidReceiver receiver)
    {
        if (!_loggedUnsupported.TryAdd(receiver.Id, 0))
            return;
        var vendorChannels = receiver.Collections.Count(c => c.UsagePage >= 0xFF00);
        CoreDiagnostics.Write(
            $"[{Name}] No battery protocol for {receiver} (mfr='{receiver.Manufacturer}', " +
            $"{receiver.Collections.Count} collections, {vendorChannels} vendor-defined). Nothing was sent to it.");
    }

    /// <summary>
    /// Headsets that show up under a second USB id: the Cloud II Core while charging, and the ROG Pelta on its cable. Both
    /// ids can answer at once.
    /// </summary>
    private static readonly (string Main, string Twin)[] Twins =
    [
        ("usb:03F00995:", "usb:03F00795:"),
        ("usb:0B051B84:", "usb:0B051B82:"),
    ];

    /// <summary>
    /// Shows a headset that answers under both of its ids once: the entry keeps the main id, and the level of the second
    /// id is used when it is newer, or charging and from the same poll. With two headsets of the same model nothing is merged.
    /// </summary>
    public static IReadOnlyList<Device> MergeTwins(IReadOnlyList<Device> devices)
    {
        var result = devices.ToList();
        foreach (var (mainPrefix, twinPrefix) in Twins)
        {
            var mains = result.Where(d => d.Id.StartsWith(mainPrefix, StringComparison.Ordinal)).ToList();
            var twins = result.Where(d => d.Id.StartsWith(twinPrefix, StringComparison.Ordinal)).ToList();
            if (mains.Count != 1 || twins.Count != 1)
                continue;
            var (main, twin) = (mains[0], twins[0]);
            result.Remove(twin);
            var samePoll = main.LastUpdated - twin.LastUpdated < TimeSpan.FromMinutes(1);
            if (twin.LastUpdated > main.LastUpdated || (twin.Charging == true && samePoll))
                result[result.IndexOf(main)] = twin with { Id = main.Id };
        }
        return result;
    }

    private static bool BelongsTo(string deviceId, HidReceiver receiver) =>
        deviceId == receiver.Id || deviceId.StartsWith(receiver.Id + ":", StringComparison.Ordinal);

    private static bool SafeCanHandle(IHidBatteryProtocol protocol, HidReceiver receiver)
    {
        try
        {
            return protocol.CanHandle(receiver);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private DeviceWatcher? CreateWatcher()
    {
        try
        {
            var selector = $"System.Devices.InterfaceClassGuid:=\"{{{HidNative.HidInterfaceClass}}}\" AND " +
                           "System.Devices.InterfaceEnabled:=System.StructuredQueryType.Boolean#True";
            var watcher = DeviceInformation.CreateWatcher(selector);
            watcher.Added += (_, _) => RaiseIfReady();
            watcher.Removed += (_, _) => RaiseIfReady();
            watcher.Updated += (_, _) => { };
            watcher.EnumerationCompleted += (_, _) => _watcherReady = true;
            watcher.Start();
            return watcher;
        }
        catch (Exception ex)
        {
            CoreDiagnostics.Write($"[{Name}] HID arrival watcher unavailable: {ex.Message}");
            return null;
        }
    }

    private void RaiseIfReady()
    {
        if (_watcherReady)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        try
        {
            if (_watcher?.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
                _watcher.Stop();
        }
        catch (Exception)
        {
            // Already stopping.
        }
    }
}
