using System.Net;
using System.Windows.Input;
using BatTray.App.Services;
using BatTray.Core;
using BatTray.Core.Estimation;
using BatTray.Core.Hid;
using BatTray.Core.Hid.Protocols;
using BatTray.Core.History;
using BatTray.Core.Models;
using BatTray.Core.Settings;
using BatTray.Core.Updates;

namespace BatTray.Tests;

/// <summary>Regression tests for the problems fixed in 1.1.3.</summary>
public sealed class Release113FixesTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "BatTray.Tests", Guid.NewGuid().ToString("N"));

    public Release113FixesTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static Device Mouse(string id, int percent) => new(id, id, DeviceKind.Mouse, percent, T0);

    // ---------- Monitor ----------

    [Fact]
    public async Task StuckProvider_DoesNotStopTheOthers_AndIsNotAskedTwice()
    {
        var stuckCalls = 0;
        var percent = 50;
        var never = new TaskCompletionSource<IReadOnlyList<Device>>();
        using var monitor = new DeviceMonitor(
        [
            new Provider(_ => { Interlocked.Increment(ref stuckCalls); return never.Task; }), // ignores cancellation too
            new Provider(_ => Task.FromResult<IReadOnlyList<Device>>([Mouse("good", percent)])),
        ], TimeSpan.FromHours(1), providerTimeout: TimeSpan.FromMilliseconds(100));
        Exception? reported = null;
        monitor.ProviderFailed += (_, f) => reported = f.Error;

        await monitor.RefreshAsync().WaitAsync(Patience);
        Assert.Equal(50, Assert.Single(monitor.Devices).BatteryPercent);
        Assert.IsType<TimeoutException>(reported);

        percent = 49;
        await monitor.RefreshAsync().WaitAsync(Patience);
        Assert.Equal(49, Assert.Single(monitor.Devices).BatteryPercent);
        Assert.Equal(1, stuckCalls);
    }

    [Fact]
    public async Task SlowProvider_KeepsItsLastDevices_AndItsLateAnswerIsUsed()
    {
        var answers = new Queue<Task<IReadOnlyList<Device>>>();
        var late = new TaskCompletionSource<IReadOnlyList<Device>>();
        answers.Enqueue(Task.FromResult<IReadOnlyList<Device>>([Mouse("slow", 80)]));
        answers.Enqueue(late.Task);
        using var monitor = new DeviceMonitor([new Provider(_ => answers.Dequeue())],
            TimeSpan.FromHours(1), providerTimeout: TimeSpan.FromMilliseconds(100));

        await monitor.RefreshAsync().WaitAsync(Patience);
        await monitor.RefreshAsync().WaitAsync(Patience); // still busy
        Assert.Equal(80, Assert.Single(monitor.Devices).BatteryPercent);

        late.SetResult([Mouse("slow", 79)]);
        await monitor.RefreshAsync().WaitAsync(Patience);
        Assert.Equal(79, Assert.Single(monitor.Devices).BatteryPercent);
    }

    [Fact]
    public async Task ProviderThatNeverAnswers_IsAskedToCancel_AndRecovers()
    {
        var calls = 0;
        using var monitor = new DeviceMonitor(
        [
            new Provider(async ct =>
            {
                if (Interlocked.Increment(ref calls) == 1)
                    await Task.Delay(Timeout.Infinite, ct);
                return [Mouse("back", 60)];
            }),
        ], TimeSpan.FromMilliseconds(50), providerTimeout: TimeSpan.FromMilliseconds(50));
        var back = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        monitor.DevicesChanged += (_, d) => { if (d.Count == 1) back.TrySetResult(); };

        monitor.Start();
        await back.Task.WaitAsync(Patience);
    }

    [Fact]
    public async Task Polling_SurvivesAFailingHandler_AndReportsTheListAgain()
    {
        using var monitor = new DeviceMonitor([new Provider(_ => Task.FromResult<IReadOnlyList<Device>>([Mouse("a", 50)]))],
            TimeSpan.FromMilliseconds(30));
        var calls = 0;
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        monitor.DevicesChanged += (_, _) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
                throw new InvalidOperationException("boom");
            second.TrySetResult();
        };

        monitor.Start();
        await second.Task.WaitAsync(Patience);
    }

    [Fact]
    public async Task Start_NeverRunsProvidersOnTheCallersContext()
    {
        var context = new CountingContext();
        var previous = SynchronizationContext.Current;
        var seen = new TaskCompletionSource<SynchronizationContext?>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var monitor = new DeviceMonitor([new Provider(async _ =>
        {
            seen.TrySetResult(SynchronizationContext.Current);
            await Task.Yield();
            return [];
        })], TimeSpan.FromHours(1));
        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            monitor.Start();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        Assert.Null(await seen.Task.WaitAsync(Patience));
        Assert.Equal(0, context.Posts);
    }

    // ---------- Logitech ----------

    [Theory]
    [InlineData(0xC52B, true)]  // Unifying
    [InlineData(0xC548, true)]  // Bolt
    [InlineData(0xC547, true)]  // Lightspeed
    [InlineData(0xC09B, true)]  // PRO X Superlight 2 on its cable
    [InlineData(0x0AB5, true)]  // G733
    [InlineData(0xC33F, false)] // G815: wired keyboard with HID++
    [InlineData(0xC262, false)] // G920 wheel
    [InlineData(0xC5FF, false)] // unknown receiver
    public void Logitech_OnlyKnownProducts(int pid, bool expected)
    {
        var receiver = new HidReceiver(
        [
            new HidCollectionInfo($@"\\?\HID#VID_046D&PID_{pid:X4}&MI_02#x", $@"HID\VID_046D&PID_{pid:X4}&MI_02\X", Guid.NewGuid(),
                0x046D, (ushort)pid, 0x0100, 0xFF00, 0x0002, 20, 20, 0, 2, null, null, []),
        ]);
        Assert.Equal(expected, new LogitechHidppProtocol().CanHandle(receiver));
    }

    // ---------- Shortcut and start-up ----------

    [Fact]
    public void Hotkey_EveryDigitRoundTrips()
    {
        for (var key = Key.D0; key <= Key.D9; key++)
        {
            var gesture = new HotkeyGesture(ModifierKeys.Control | ModifierKeys.Alt, key);
            Assert.Equal(gesture, HotkeyGesture.Parse(gesture.ToString()));
        }
        Assert.Equal(Key.B, HotkeyGesture.Parse("Ctrl+Alt+B")?.Key);
        Assert.Equal(Key.F5, HotkeyGesture.Parse("Ctrl+F5")?.Key);
        Assert.Equal(Key.NumPad3, HotkeyGesture.Parse("Ctrl+NumPad3")?.Key);
    }

    [Theory]
    [InlineData("Ctrl+Alt+13")]  // a raw key code, not a key
    [InlineData("Ctrl+1+2")]
    [InlineData("1")]
    public void Hotkey_RejectsNumbersThatAreNotADigitKey(string text) => Assert.Null(HotkeyGesture.Parse(text));

    [Theory]
    [InlineData(null, false)]
    [InlineData(new byte[0], false)]
    [InlineData(new byte[] { 0x02, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 0x06, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 0x01, 0, 0, 0, 1 }, true)]
    [InlineData(new byte[] { 0x03, 0, 0, 0, 1 }, true)]
    public void StartupApproval_OddFirstByteMeansSwitchedOff(byte[]? value, bool blocked) =>
        Assert.Equal(blocked, StartupApproval.IsBlocked(value));

    // ---------- Updates ----------

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task UpdateCheck_GitHubError_IsNotUpToDate(HttpStatusCode status)
    {
        var checker = new UpdateChecker(new HttpClient(new Handler((_, _) => Task.FromResult(new HttpResponseMessage(status)))));
        await Assert.ThrowsAsync<HttpRequestException>(() => checker.FindNewerAsync(new Version(1, 0, 0)));
    }

    [Fact]
    public async Task UpdateCheck_UnreadableAnswer_IsNotUpToDate()
    {
        var checker = new UpdateChecker(new HttpClient(new Handler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>") }))));
        await Assert.ThrowsAsync<InvalidOperationException>(() => checker.FindNewerAsync(new Version(1, 0, 0)));
    }

    private static readonly ReleaseAsset Asset = new("BatTray-Setup-1.2.0.msi",
        UpdateChecker.DownloadPrefix + "v1.2.0/BatTray-Setup-1.2.0.msi", 10, new string('0', 64));

    private static HttpClient StalledClient() => new(new Handler(async (_, ct) =>
    {
        await Task.Delay(Timeout.Infinite, ct);
        return new HttpResponseMessage(HttpStatusCode.OK);
    }));

    [Fact]
    public async Task Download_ThatStalls_FailsInsteadOfLookingCancelled()
    {
        var downloader = new UpdateDownloader(StalledClient(), stallTimeout: TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAsync<IOException>(() => downloader.DownloadAsync(Asset, _folder).WaitAsync(Patience));
        Assert.Empty(Directory.EnumerateFiles(_folder));
    }

    [Fact]
    public async Task Download_CancelledByTheUser_StaysACancellation()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new UpdateDownloader(StalledClient()).DownloadAsync(Asset, _folder, cancellationToken: cts.Token).WaitAsync(Patience));
    }

    // ---------- Damaged files ----------

    [Fact]
    public void Settings_UnreadableFile_IsKeptBeforeSavingOverIt()
    {
        var path = Path.Combine(_folder, "settings.json");
        File.WriteAllText(path, "{ damaged");
        var store = new SettingsStore(path);

        Assert.Equal(30, store.Load().LowThreshold);
        Assert.Equal("{ damaged", File.ReadAllText(path)); // loading changes nothing
        store.Save(new AppSettings { LowThreshold = 40 });

        Assert.Equal("{ damaged", File.ReadAllText(Path.Combine(_folder, "settings.unreadable.json")));
        Assert.Equal(40, store.Load().LowThreshold);
    }

    [Fact]
    public void Settings_LockedFile_IsNotOverwritten()
    {
        var path = Path.Combine(_folder, "settings.json");
        var store = new SettingsStore(path);
        store.Save(new AppSettings { LowThreshold = 44 });
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(30, store.Load().LowThreshold);
            Assert.ThrowsAny<IOException>(() => store.Save(new AppSettings()));
        }
        Assert.Equal(44, new SettingsStore(path).Load().LowThreshold);
    }

    [Fact]
    public void Estimates_UnreadableFile_IsKeptBeforeSavingOverIt()
    {
        var path = Path.Combine(_folder, "estimates.json");
        File.WriteAllText(path, "[ damaged");
        var store = new EstimateStore(path);
        Assert.Empty(store.Load());
        store.Save([]);
        Assert.Equal("[ damaged", File.ReadAllText(Path.Combine(_folder, "estimates.unreadable.json")));
    }

    [Fact]
    public void History_IdsDifferingOnlyInCase_AreMerged()
    {
        var path = Path.Combine(_folder, "history.json");
        File.WriteAllText(path, """
            { "bt:AA": [{ "time": "2026-12-21T10:00:00+00:00", "percent": 60 }],
              "BT:aa": [{ "time": "2026-12-21T09:00:00+00:00", "percent": 70 }],
              "bt:BB": null }
            """);
        var history = new BatteryHistory(new HistoryStore(path).Load());
        Assert.Equal([70, 60], history.For("bt:aa", T0).Select(p => p.Percent));
    }

    [Fact]
    public void MarkDirty_AsksForAnotherSave()
    {
        var history = new BatteryHistory();
        history.Record([Mouse("a", 50)], T0);
        history.Snapshot(markSaved: true);
        Assert.False(history.IsDirty);
        history.MarkDirty();
        Assert.True(history.IsDirty);
    }

    // ---------- Helpers ----------

    private sealed class Provider(Func<CancellationToken, Task<IReadOnlyList<Device>>> read) : IBatteryProvider
    {
        public string Name => "Test";
        public event EventHandler? Changed { add { } remove { } }
        public Task<IReadOnlyList<Device>> GetDevicesAsync(CancellationToken cancellationToken = default) => read(cancellationToken);
        public void Dispose() { }
    }

    private sealed class CountingContext : SynchronizationContext
    {
        public int Posts;
        public override void Post(SendOrPostCallback d, object? state) { Interlocked.Increment(ref Posts); base.Post(d, state); }
    }

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => answer(request, cancellationToken);
    }
}
