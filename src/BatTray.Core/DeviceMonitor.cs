using BatTray.Core.Models;

namespace BatTray.Core;

/// <summary>
/// Polls every provider, merges their results and reports changes. Providers can also request an
/// immediate refresh through <see cref="IBatteryProvider.Changed"/>.
/// <see cref="DevicesChanged"/> is raised on a thread-pool thread.
/// </summary>
public sealed class DeviceMonitor : IDisposable
{
    /// <summary>Delay applied after a provider signals a change, so bursts of events cause a single refresh.</summary>
    private static readonly TimeSpan ChangeDebounce = TimeSpan.FromMilliseconds(500);

    /// <summary>A poll waits at most this long for one provider; the others are reported without it.</summary>
    private static readonly TimeSpan DefaultProviderTimeout = TimeSpan.FromSeconds(20);

    /// <summary>A provider that is still busy keeps its last devices for this long.</summary>
    private static readonly TimeSpan KeepLastFor = TimeSpan.FromMinutes(5);

    private readonly IReadOnlyList<ProviderSlot> _providers;
    private readonly TimeSpan _interval;
    private readonly TimeSpan _providerTimeout;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _wake = new(0);
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private IReadOnlyList<Device> _devices = [];

    public DeviceMonitor(IEnumerable<IBatteryProvider> providers, TimeSpan interval, TimeSpan? providerTimeout = null)
    {
        _providers = providers.Select(p => new ProviderSlot(p)).ToList();
        _interval = interval;
        _providerTimeout = providerTimeout ?? DefaultProviderTimeout;
        foreach (var slot in _providers)
            slot.Provider.Changed += OnProviderChanged;
    }

    public event EventHandler<IReadOnlyList<Device>>? DevicesChanged;

    /// <summary>Raised when a provider fails; the remaining providers keep working.</summary>
    public event EventHandler<(IBatteryProvider Provider, Exception Error)>? ProviderFailed;

    public IReadOnlyList<Device> Devices => _devices;

    /// <summary>Starts polling on the thread pool, so slow device scans never run on the caller's (UI) thread.</summary>
    public void Start()
    {
        var token = _cts.Token;
        _ = Task.Run(() => RunAsync(token), CancellationToken.None);
    }

    /// <summary>Asks the background loop to refresh as soon as possible.</summary>
    public void RequestRefresh()
    {
        if (_wake.CurrentCount == 0)
            _wake.Release();
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        await _refreshGate.WaitAsync(cancellationToken);
        try
        {
            var results = await Task.WhenAll(_providers.Select(p => QueryAsync(p, cancellationToken)));
            var merged = Merge(results.SelectMany(r => r));

            if (!merged.SequenceEqual(_devices))
            {
                var previous = _devices;
                _devices = merged;
                try
                {
                    DevicesChanged?.Invoke(this, merged);
                }
                catch
                {
                    _devices = previous; // nobody got the new list: report it again on the next poll
                    throw;
                }
            }
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    /// <summary>
    /// Merges devices reported by several providers: when two share the same <see cref="Device.Id"/>,
    /// the reading with a known percentage wins, then a measured one over an estimate, then the most recent one. A known
    /// <see cref="DeviceKind"/> reported by any provider is kept even if the winning reading has none.
    /// Devices no provider could measure are dropped. Result is sorted by name.
    /// </summary>
    public static IReadOnlyList<Device> Merge(IEnumerable<Device> devices) =>
        MergeSameNamedControllers(MergeById(devices))
            .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>
    /// A Bluetooth controller can be reported both by its Bluetooth address and by Windows.Gaming.Input
    /// under a different id; game controllers with the same name are treated as one device.
    /// </summary>
    private static IEnumerable<Device> MergeSameNamedControllers(IEnumerable<Device> devices) =>
        devices
            .GroupBy(d => d.Kind == DeviceKind.Gamepad ? "gamepad:" + d.Name.ToUpperInvariant() : "id:" + d.Id)
            .Select(g => g
                .OrderByDescending(d => d.Charging.HasValue)
                .ThenByDescending(d => d.LastUpdated)
                .First());

    /// <summary>Readings this close to the newest one count as the same poll.</summary>
    private static readonly TimeSpan SamePollWindow = TimeSpan.FromMinutes(2);

    private static IEnumerable<Device> MergeById(IEnumerable<Device> devices) =>
        devices
            .GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Any(d => d.BatteryPercent.HasValue))
            .Select(g =>
            {
                // Among readings taken in the same poll, the provider listed first wins (e.g. the per-earbud
                // reading over Windows' single Bluetooth level); otherwise the most recent reading wins.
                var newest = g.Max(d => d.LastUpdated);
                var winner = g
                    .OrderByDescending(d => d.BatteryPercent.HasValue)
                    .ThenBy(d => d.Estimated)
                    .ThenByDescending(d => newest - d.LastUpdated <= SamePollWindow ? newest : d.LastUpdated)
                    .First();
                var knownKind = g.Select(d => d.Kind).FirstOrDefault(k => k != DeviceKind.Other);
                return winner.Kind == DeviceKind.Other && knownKind != DeviceKind.Other
                    ? winner with { Kind = knownKind }
                    : winner;
            });

    private void OnProviderChanged(object? sender, EventArgs e) => RequestRefresh();

    /// <summary>
    /// Asks one provider for its devices, waiting at most the provider timeout. A provider that is still busy is
    /// left running (never asked twice at once) and its last devices are used meanwhile; it is asked to cancel
    /// after four timeouts. A late answer triggers another refresh, which picks it up.
    /// </summary>
    private async Task<IReadOnlyList<Device>> QueryAsync(ProviderSlot slot, CancellationToken ct)
    {
        try
        {
            if (slot.Running is null)
            {
                slot.Running = Task.Run(() => RunProviderAsync(slot.Provider, ct), ct);
                if (await Task.WhenAny(slot.Running, Task.Delay(_providerTimeout, ct)) != slot.Running)
                {
                    ct.ThrowIfCancellationRequested();
                    _ = slot.Running.ContinueWith(_ => RequestRefresh(), CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                    ProviderFailed?.Invoke(this, (slot.Provider,
                        new TimeoutException($"No answer within {_providerTimeout.TotalSeconds:0.#} s; the other devices are not waiting for it.")));
                }
            }

            if (!slot.Running.IsCompleted)
                return DateTimeOffset.UtcNow - slot.LastAnswer <= KeepLastFor ? slot.LastDevices : [];

            var finished = slot.Running;
            slot.Running = null;
            slot.LastDevices = [];
            slot.LastDevices = await finished;
            slot.LastAnswer = DateTimeOffset.UtcNow;
            return slot.LastDevices;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return [];
        }
        catch (Exception ex)
        {
            ProviderFailed?.Invoke(this, (slot.Provider, ex));
            return [];
        }
    }

    private async Task<IReadOnlyList<Device>> RunProviderAsync(IBatteryProvider provider, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(_providerTimeout * 4);
        return await provider.GetDevicesAsync(limit.Token);
    }

    private async Task RunAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await RefreshAsync(ct);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    // One bad refresh must never end the polling for good.
                    CoreDiagnostics.Write($"Refresh failed; trying again on the next poll: {ex}");
                }

                var woken = await _wake.WaitAsync(_interval, ct);
                if (woken)
                {
                    await Task.Delay(ChangeDebounce, ct);
                    while (_wake.CurrentCount > 0)
                        _wake.Wait(0, ct);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public void Dispose()
    {
        foreach (var slot in _providers)
            slot.Provider.Changed -= OnProviderChanged;
        _cts.Cancel();
        _cts.Dispose();
    }

    /// <summary>A provider and its state between polls. Only touched while the refresh gate is held.</summary>
    private sealed class ProviderSlot(IBatteryProvider provider)
    {
        public IBatteryProvider Provider { get; } = provider;
        public Task<IReadOnlyList<Device>>? Running { get; set; }
        public IReadOnlyList<Device> LastDevices { get; set; } = [];
        public DateTimeOffset LastAnswer { get; set; }
    }
}
