using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using BatTray.App.Customize;
using BatTray.App.Diagnostics;
using BatTray.App.Icons;
using BatTray.App.Localization;
using BatTray.App.Panel;
using BatTray.App.Services;
using BatTray.App.Settings;
using BatTray.App.Taskbar;
using BatTray.App.Theme;
using BatTray.App.Tray;
using BatTray.App.Usage;
using BatTray.App.ViewModels;
using BatTray.Core;
using BatTray.Core.Estimation;
using BatTray.Core.History;
using BatTray.Core.Models;
using BatTray.Core.Providers;
using BatTray.Core.Settings;
using BatTray.Core.Updates;

namespace BatTray.App;

/// <summary>
/// Entry point. Command-line options:
///   --mode child|overlay   taskbar anchoring strategy (default: child)
///   --demo                 simulated devices instead of real readings
///   --list-devices         log one reading of every provider and exit (diagnostics)
///   --uninstall-cleanup    used by the uninstaller: disable start with Windows, close BatTray, exit
///   --settings             open the settings window once BatTray has started
///   --show-panel           open the detail panel after start-up, as the keyboard shortcut does (to check its look)
///   --show-menu            open the BatTray menu after start-up and reopen it when it closes (3 times; to check its look)
/// </summary>
public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Local\KoratSolutions.BatTray";
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan DemoPollInterval = TimeSpan.FromSeconds(5);

    private readonly SettingsStore _settingsStore = new();
    private readonly BatteryAlertTracker _alerts = new();
    private readonly FullChargeTracker _fullCharge = new();
    private readonly HistoryStore _historyStore = new();
    private BatteryHistory _history = new();
    private GlobalHotkey? _hotkey;
    private SessionCloseWindow? _sessionClose;
    private bool _hotkeyOk = true;
    private readonly EstimateStore _estimateStore = new();
    private static readonly TimeSpan EstimateSaveInterval = TimeSpan.FromMinutes(5);
    private AppSettings _settings = new();
    private IReadOnlyList<Device> _rawDevices = [];   // as reported by the providers
    private IReadOnlyList<Device> _devices = [];      // with the user's names and icons
    private IReadOnlyList<IBatteryProvider> _providers = [];

    private Mutex? _singleInstance;
    private ThemeWatcher? _theme;
    private TaskbarWatcher? _watcher;
    private WidgetSet? _widgets;
    private TaskButtonsProbe? _buttonsProbe;
    private DeviceMonitor? _monitor;
    private TrayIconHost? _tray;
    private ContextMenu? _widgetMenu;
    private MenuPresenter? _menuPresenter;
    private DetailPanel? _panel;
    private DeviceMenuActions? _menuActions;
    private BatteryEstimator? _estimator;
    private UsageActivityMonitor? _usage;
    private HidDongleBatteryProvider? _hidProvider;
    private DispatcherTimer? _estimateSaveTimer;
    private readonly UpdateChecker _updateChecker = new();
    private DispatcherTimer? _updateTimer;
    private ReleaseInfo? _update;
    private Version? _notifiedUpdate;
    private static readonly TimeSpan FirstUpdateCheck = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan UpdateCheckInterval = TimeSpan.FromHours(24);
    private static readonly TimeSpan UpdateRetryInterval = TimeSpan.FromMinutes(30); // after a failed check (e.g. no network yet)

    /// <summary>Container id Windows gives to built-in devices (laptop keyboard, speakers…).</summary>
    private static readonly Guid BuiltInContainer = new("00000000-0000-0000-ffff-ffffffffffff");

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Error("Unhandled exception.", args.ExceptionObject as Exception);
        CoreDiagnostics.Sink = Log.Info;

        var demo = HasFlag(e.Args, "--demo");

        if (HasFlag(e.Args, "--uninstall-cleanup"))
        {
            UninstallCleanup();
            Shutdown();
            return;
        }

        if (HasFlag(e.Args, "--list-devices"))
        {
            await ListDevicesAsync(demo);
            Shutdown();
            return;
        }

        _singleInstance = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var isFirst);
        if (!isFirst)
        {
            Log.Info("Another BatTray instance is already running; exiting.");
            Shutdown();
            return;
        }

        var mode = ParseMode(e.Args);
        Log.Info($"BatTray {typeof(App).Assembly.GetName().Version} starting (mode {mode}{(demo ? ", demo" : string.Empty)}).");

        var firstRun = !System.IO.File.Exists(_settingsStore.Path);
        _settings = _settingsStore.Load();
        L.Apply(_settings.Language);
        if (firstRun && !demo)
        {
            // First start after installing: start with Windows by default (it can be turned off in Settings).
            AutoStart.SetEnabled(true);
            SaveSettings();
            Log.Info("First run: start with Windows turned on.");
        }
        AutoStart.RefreshPathIfEnabled();
        _theme = new ThemeWatcher(Resources, _settings.Theme);
        if (_settings.BatteryHistory)
            _history = new BatteryHistory(_historyStore.Load()); // demo mode reads it too, but never saves
        else if (!_settings.BatteryHistory)
            DeleteHistoryFile();

        _menuActions = new DeviceMenuActions(SetDeviceHidden, ShowSettings, ReportProblem, About.AboutWindow.ShowSingle,
            About.AboutWindow.OpenUserGuide, ConfigureEstimate, MarkCharged, StopEstimate, SetLevel, UseFixedLevel,
            SetReceiverIgnored, CustomizeDevices, OpenUpdate,
            language => UpdateSettings(s => s with { Language = language }),
            theme => UpdateSettings(s => s with { Theme = theme }),
            () => Shutdown());

        _menuPresenter = new MenuPresenter();

        // Taskbar widgets (one per taskbar): left click opens the detail panel, right click the shared menu.
        _panel = new DetailPanel();
        _widgetMenu = new ContextMenu();
        _widgets = new WidgetSet(mode, _settings.ShowOnAllTaskbars, ShowPanel, () => ShowMenu(_widgetMenu));

        // Tray icon: always reachable, even when the widget has no room on the taskbar.
        _tray = new TrayIconHost(new ContextMenu());
        _tray.MenuRequested += () => ShowMenu(_tray.Menu);
        _tray.PanelRequested += ShowPanel;
        MenuPresenter.Track(_widgetMenu);
        MenuPresenter.Track(_tray.Menu);
        _tray.Show(_theme.IsLight);

        _watcher = new TaskbarWatcher();
        _watcher.Changed += _widgets.UpdateTaskbars;
        _watcher.ForegroundChanged += _widgets.BringToFront;
        _theme.ThemeChanged += () =>
        {
            _widgets.Reposition();
            _tray.SetTheme(_theme.IsLight);
            // A closed menu is not told about resource changes: rebuild its template so the frame
            // (background, border) picks up the new colours the next time it opens.
            foreach (var menu in new[] { _tray.Menu, _widgetMenu })
                RefreshTemplate(menu);
        };

        _buttonsProbe = new TaskButtonsProbe(Dispatcher);
        _buttonsProbe.Changed += _widgets.SetTaskButtonsRight;

        // Usage-based estimates for devices that do not report their battery.
        _estimator = new BatteryEstimator(_estimateStore.Load());
        if (!demo)
        {
            _usage = new UsageActivityMonitor(_estimator);
            _estimateSaveTimer = new DispatcherTimer { Interval = EstimateSaveInterval };
            _estimateSaveTimer.Tick += (_, _) =>
            {
                SaveEstimates(onlyIfDirty: true);
                SaveHistory();
            };
            _estimateSaveTimer.Start();
        }

        _providers = CreateProviders(demo, _estimator);
        _hidProvider = _providers.OfType<HidDongleBatteryProvider>().FirstOrDefault();
        _monitor = new DeviceMonitor(_providers, demo ? DemoPollInterval : PollInterval);
        _monitor.DevicesChanged += OnDevicesChanged;
        _monitor.ProviderFailed += (_, f) => Log.Error($"Provider '{f.Provider.Name}' failed.", f.Error);

        // Optional daily check for a newer release on GitHub.
        _updateTimer = new DispatcherTimer { Interval = FirstUpdateCheck };
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = UpdateCheckInterval;
            await CheckForUpdateAsync(manual: false);
        };
        if (!demo)
            _updateTimer.Start();

        // Lets installers and the end of the Windows session close BatTray (it has no visible window).
        _sessionClose = new SessionCloseWindow(() => Shutdown());

        // Keyboard shortcut that opens the panel.
        _hotkey = new GlobalHotkey();
        _hotkey.Pressed += ShowPanelFromHotkey;
        ApplyHotkey();

        RefreshUi();
        _watcher.Start();
        _buttonsProbe.Start();
        _monitor.Start();

        if (HasFlag(e.Args, "--show-panel"))
        {
            // Opens the panel once the first readings are in, as the keyboard shortcut does.
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                ShowPanelFromHotkey();
            };
            timer.Start();
        }
        if (demo && HasFlag(e.Args, "--show-update"))
        {
            // Demo only: shows the update window for an imaginary version (to check its look; nothing is downloaded
            // unless "Download and install" is pressed, and the fake address is refused before any request).
            var fake = new ReleaseInfo(new Version(9, 9, 9), "v9.9.9", UpdateChecker.ReleasesPage,
                new ReleaseAsset("BatTray-Setup-9.9.9.msi", UpdateChecker.DownloadPrefix + "v9.9.9/BatTray-Setup-9.9.9.msi", 1, new string('0', 64)));
            _ = Dispatcher.BeginInvoke(() => OpenUpdate(fake), DispatcherPriority.ApplicationIdle);
        }
        if (HasFlag(e.Args, "--settings"))
            _ = Dispatcher.BeginInvoke(ShowSettings, DispatcherPriority.ApplicationIdle);
        if (HasFlag(e.Args, "--show-menu"))
        {
            // Opens the menu after start-up and again each time it closes (three times in all), so its look can
            // be checked before and after changing theme or language from inside it.
            var opened = 0;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            timer.Tick += (_, _) =>
            {
                timer.Interval = TimeSpan.FromSeconds(2);
                if (_tray is null || _tray.Menu.IsOpen)
                    return;
                if (++opened > 3)
                {
                    timer.Stop();
                    return;
                }
                ShowMenu(_tray.Menu);
            };
            timer.Start();
        }
    }

    private static IReadOnlyList<IBatteryProvider> CreateProviders(bool demo, BatteryEstimator? estimator)
    {
        if (demo)
            return [new FakeBatteryProvider(simulateDrain: true)];

        List<IBatteryProvider> providers =
        [
            // Earbuds and headsets read directly: listed before the Windows Bluetooth providers so their more
            // detailed reading (left / right / case) wins when both report the same device.
            new AirPodsBatteryProvider(),
            new FastPairBatteryProvider(),
            new GalaxyBudsBatteryProvider(),
            new NothingEarBatteryProvider(),
            new GameSirBleBatteryProvider(),
            new HeadsetControlBatteryProvider(),
            new AtkSerialHeadsetProvider(),
            new BleGattBatteryProvider(),
            new BluetoothPnpBatteryProvider(),
            new HidDongleBatteryProvider(),
            new GameControllerBatteryProvider(),
            new SonyControllerBatteryProvider(),
        ];
        if (estimator is not null)
            providers.Add(new EstimatedBatteryProvider(estimator));
        return providers;
    }

    private void OnDevicesChanged(object? sender, IReadOnlyList<Device> devices)
    {
        Log.Info($"Devices: {(devices.Count == 0 ? "none" : string.Join(", ", devices.Select(d => $"{d.Name} {d.BatteryPercent?.ToString() ?? "?"}% [{d.Source}]")))}");
        Dispatcher.BeginInvoke(() =>
        {
            _rawDevices = devices;
            RebuildDevices();
            if (_settings.BatteryHistory)
                _history.Record(devices, DateTimeOffset.UtcNow);
            RefreshUi();
            AnnounceBatteries();
        });
    }

    /// <summary>Applies the user's names, icons and order to the devices reported by the providers.</summary>
    private void RebuildDevices() => _devices = _settings.Order(_rawDevices.Select(_settings.Customize));

    private void AnnounceBatteries()
    {
        // Trackers always run so they keep their state; notifications respect the settings.
        var low = _alerts.Evaluate(_devices, d => _settings.AlertThresholdFor(d.Id), _settings.LowThreshold);
        var full = _fullCharge.Evaluate(_devices);
        if (_tray is null)
            return;

        foreach (var device in low)
        {
            Log.Info($"Low battery alert: {device.Name} at {device.BatteryPercent}%{(device.Estimated ? " (estimated)" : string.Empty)}.");
            _tray.Notify(
                device.Estimated ? L.LowBatteryEstimatedTitle(device.Name, device.BatteryPercent) : L.LowBatteryTitle(device.Name, device.BatteryPercent),
                L.LowBatteryMessage);
        }

        if (!_settings.FullChargeAlerts)
            return;
        foreach (var device in full)
        {
            Log.Info($"Full charge: {device.Name}.");
            _tray.Notify(L.FullChargeTitle(device.Name), L.FullChargeMessage);
        }
    }

    private WidgetDisplay Display => new(_settings.WidgetPercent, _settings.PercentBelow, _settings.WidgetSize);


    /// <summary>Pushes the current devices and settings to the widget, the tray icon and both menus. UI thread only.</summary>
    private void RefreshUi()
    {
        var visible = _devices.Where(d => !_settings.IsHidden(d.Id)).ToList();
        _widgets?.SetDevices(visible, _settings.LowThreshold, _settings.CriticalThreshold, Display);

        _tray?.SetDevices(_devices);

        // Menus are rebuilt when they open; refresh closed ones so their size is right on the next open.
        foreach (var menu in new[] { _tray?.Menu, _widgetMenu })
        {
            if (menu is { IsOpen: false })
                FillMenu(menu);
        }

        // Text width may change (e.g. 100% → 99%): recompute the size once layout has run.
        Dispatcher.BeginInvoke(() => _widgets?.Reposition(), DispatcherPriority.Loaded);
    }

    private void ShowPanel()
    {
        if (_panel is null || TaskbarLocator.TryLocateUnderCursor() is not { } taskbar)
            return;
        FillPanel();
        _panel.ShowNearCursor(taskbar.Taskbar, taskbar.Monitor);
    }

    /// <summary>Keyboard shortcut: opens (or closes) the panel above the primary taskbar, next to the widget.</summary>
    private void ShowPanelFromHotkey()
    {
        if (_panel is null || TaskbarLocator.TryLocate() is not { } taskbar)
            return;
        FillPanel();
        _panel.ShowAt(taskbar.Taskbar, taskbar.Monitor, taskbar.NotifyArea.Left);
    }

    private void FillPanel()
    {
        var now = DateTimeOffset.UtcNow;
        _panel?.SetItems(_devices
            .Select(d => DetailPanelItem.From(d, _settings.LowThreshold, _settings.CriticalThreshold, _settings.IsHidden(d.Id), EstimateDetails(d),
                _settings.BatteryHistory && !d.Estimated ? _history.For(d.Id, now) : null))
            .ToList());
    }

    private void ApplyHotkey()
    {
        if (_hotkey is null)
            return;
        var gesture = _settings.HotkeyEnabled ? HotkeyGesture.Parse(_settings.Hotkey) : null;
        _hotkeyOk = _hotkey.Set(gesture);
        Log.Info(gesture is null ? "Keyboard shortcut off." : _hotkeyOk ? $"Keyboard shortcut {gesture} registered." : $"Keyboard shortcut {gesture} is used by another app.");
    }

    private static void RefreshTemplate(Control control)
    {
        control.Template = null;
        control.ClearValue(Control.TemplateProperty);
        control.ApplyTemplate();
    }

    private void ShowMenu(ContextMenu menu)
    {
        if (menu.IsOpen || _menuPresenter is null)
            return;
        FillMenu(menu);
        _menuPresenter.Show(menu);
    }

    private void FillMenu(ContextMenu menu)
    {
        if (_menuActions is null)
            return;
        var candidates = EstimateCandidates();
        var model = new DeviceMenuModel(
            _devices,
            candidates.Where(c => !_settings.IsIgnored(c.Id) || c.Estimate is not null).ToList(),
            candidates.Where(c => _settings.IsIgnored(c.Id) && c.Estimate is null).ToList(),
            _settings,
            _update,
            L.Spanish,
            !(_theme?.IsAppLight ?? true));
        DeviceMenu.Fill(menu, model, _menuActions);
    }

    // ---------- Usage-based estimates ----------

    /// <summary>Receivers that report no battery, plus every device already estimated.</summary>
    private IReadOnlyList<EstimateCandidate> EstimateCandidates()
    {
        if (_estimator is null)
            return [];
        var candidates = new Dictionary<string, EstimateCandidate>(StringComparer.OrdinalIgnoreCase);
        foreach (var receiver in _hidProvider?.ReceiversWithoutProtocol ?? [])
        {
            // Built-in devices (the laptop keyboard…) are wired: never offer them.
            if (receiver.ContainerId is not { } container || container == BuiltInContainer)
                continue;
            var estimate = _estimator.Get(receiver.Id);
            candidates[receiver.Id] = new EstimateCandidate(receiver.Id,
                estimate?.Name ?? _usage?.FindAudioName(receiver.Id) ?? receiver.DisplayName, receiver.InferKind(), estimate);
        }
        foreach (var estimate in _estimator.Snapshot())
            candidates.TryAdd(estimate.DeviceId, new EstimateCandidate(estimate.DeviceId, estimate.Name, estimate.Kind, estimate));
        return candidates.Values.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private void ConfigureEstimate(string deviceId)
    {
        if (_estimator is null || EstimateCandidates().FirstOrDefault(c => c.Id == deviceId) is not { } candidate)
            return;

        var existing = candidate.Estimate;
        var name = existing?.Name ?? _usage?.FindAudioName(deviceId) ?? candidate.Name;
        var hours = existing?.RatedHours ?? BatteryEstimator.DefaultRatedHours(candidate.Kind);
        var percent = existing is null ? 100 : BatteryEstimator.Percent(existing, DateTimeOffset.UtcNow);

        var dialog = new EstimateDialog(name, hours, percent);
        if (dialog.ShowDialog() != true)
            return;

        _estimator.Configure(deviceId, dialog.DeviceName, candidate.Kind, dialog.RatedHours, dialog.CurrentPercent, DateTimeOffset.UtcNow);
        Log.Info($"Usage estimate set for {dialog.DeviceName} ({deviceId}): {dialog.RatedHours} h, now {dialog.CurrentPercent}%.");
        SaveEstimates(onlyIfDirty: false);
    }

    /// <summary>
    /// Sets the level of a device without battery data (asks for it when <paramref name="percent"/> is null).
    /// A device with no entry yet gets a fixed level; an existing entry keeps its mode.
    /// </summary>
    private void SetLevel(string deviceId, int? percent)
    {
        if (_estimator is null || EstimateCandidates().FirstOrDefault(c => c.Id == deviceId) is not { } candidate)
            return;

        if (percent is null)
        {
            var current = candidate.Estimate is { } e ? BatteryEstimator.Percent(e, DateTimeOffset.UtcNow) : 100;
            var dialog = new LevelDialog(candidate.Estimate?.Name ?? candidate.Name, current);
            if (dialog.ShowDialog() != true)
                return;
            percent = dialog.Percent;
        }

        var now = DateTimeOffset.UtcNow;
        if (candidate.Estimate is null)
            _estimator.SetFixed(deviceId, _usage?.FindAudioName(deviceId) ?? candidate.Name, candidate.Kind, percent.Value, now);
        else
            _estimator.SetLevel(deviceId, percent.Value, now);
        Log.Info($"Level of {deviceId} set to {percent}%.");
        SaveEstimates(onlyIfDirty: false);
    }

    /// <summary>Switches a device to a fixed level, keeping its current value.</summary>
    private void UseFixedLevel(string deviceId)
    {
        if (_estimator?.Get(deviceId) is not { } e || e.IsFixed)
        {
            RefreshUi(); // re-checks the menu item when it was already fixed
            return;
        }
        _estimator.SetFixed(deviceId, e.Name, e.Kind, BatteryEstimator.Percent(e, DateTimeOffset.UtcNow), DateTimeOffset.UtcNow);
        Log.Info($"{deviceId} switched to a fixed level.");
        SaveEstimates(onlyIfDirty: false);
    }

    private void MarkCharged(string deviceId)
    {
        _estimator?.MarkCharged(deviceId, DateTimeOffset.UtcNow);
        Log.Info($"Usage estimate reset to 100% for {deviceId}.");
        SaveEstimates(onlyIfDirty: false);
    }

    private void StopEstimate(string deviceId)
    {
        _estimator?.Remove(deviceId);
        Log.Info($"Usage estimate removed for {deviceId}.");
        SaveEstimates(onlyIfDirty: false);
    }

    private string? EstimateDetails(Device device)
    {
        if (!device.Estimated || _estimator?.Get(device.Id) is not { } e)
            return null;
        var now = DateTimeOffset.UtcNow;
        var since = now - e.ChargedAt;
        var used = BatteryEstimator.UsedHoursAt(e, now);
        var ago = since.TotalDays >= 1 ? $"{(int)since.TotalDays} d" : since.TotalHours >= 1 ? $"{(int)since.TotalHours} h" : $"{(int)since.TotalMinutes} min";
        if (e.IsFixed)
            return L.SetManuallyAgo(ago);
        return L.EstimatedDetails(used < 1 ? $"{used * 60:0} min" : $"{used:0.#} h", e.RatedHours, ago);
    }

    private void SaveEstimates(bool onlyIfDirty)
    {
        if (_estimator is null || (onlyIfDirty && !_estimator.IsDirty))
            return;
        try
        {
            _estimateStore.Save(_estimator.Snapshot(markSaved: true));
        }
        catch (Exception ex)
        {
            _estimator.MarkDirty(); // try again on the next save
            Log.Error($"Could not save estimates to {_estimateStore.Path}.", ex);
        }
    }

    private void SetDeviceHidden(string deviceId, bool hidden)
    {
        _settings = _settings.WithHidden(deviceId, hidden);
        SaveSettings();
        Log.Info($"Device {deviceId} {(hidden ? "hidden from" : "shown on")} the taskbar.");
        RefreshUi();
    }

    private void SetReceiverIgnored(string receiverId, bool ignored)
    {
        _settings = _settings.WithIgnored(receiverId, ignored);
        SaveSettings();
        Log.Info($"Receiver {receiverId} {(ignored ? "hidden from" : "shown again in")} the menu.");
        RefreshUi();
    }

    // ---------- Settings ----------

    private void ShowSettings() =>
        SettingsWindow.ShowSingle(new SettingsContext(
            () => _settings,
            UpdateSettings,
            AutoStart.IsEnabled,
            AutoStart.IsOverridden,
            SetStartWithWindows,
            () => CheckForUpdateAsync(manual: true),
            OpenUpdate,
            SaveDiagnostics,
            DiagnosticsReport.OpenLogFolder,
            ClearHistory,
            CustomizeDevices,
            () => _hotkeyOk,
            About.AboutWindow.DisplayVersion));

    /// <summary>Applies a change made in the settings window, saves it and refreshes everything it affects.</summary>
    private void UpdateSettings(Func<AppSettings, AppSettings> change)
    {
        var before = _settings;
        _settings = change(_settings).Normalize();
        SaveSettings();

        if (_settings.Language != before.Language)
            L.Apply(_settings.Language);
        if (_settings.Theme != before.Theme)
            _theme?.SetMode(_settings.Theme);
        if (_settings.CheckForUpdates && !before.CheckForUpdates)
            _ = CheckForUpdateAsync(manual: false);
        if (!_settings.CheckForUpdates)
            _update = null;
        if (_settings.Hotkey != before.Hotkey || _settings.HotkeyEnabled != before.HotkeyEnabled)
            ApplyHotkey();
        if (!_settings.BatteryHistory && before.BatteryHistory)
            ClearHistory();
        if (!_settings.DeviceOrder.SequenceEqual(before.DeviceOrder))
            RebuildDevices();

        Log.Info("Settings changed.");
        RefreshUi();
    }

    private void SetStartWithWindows(bool enabled)
    {
        AutoStart.SetByUser(enabled);
        RefreshUi();
    }

    // ---------- Updates ----------

    /// <summary>
    /// Asks GitHub for a newer release. Automatic checks respect the setting and notify once per version;
    /// a manual check (from Settings) always runs and throws when GitHub cannot be reached.
    /// </summary>
    private async Task<ReleaseInfo?> CheckForUpdateAsync(bool manual)
    {
        if (!manual && !_settings.CheckForUpdates)
            return null;
        var current = Version.Parse(About.AboutWindow.DisplayVersion);
        try
        {
            var release = await _updateChecker.FindNewerAsync(current);
            _update = release;
            Log.Info(release is null ? "Update check: up to date." : $"Update check: {release.Tag} available.");
            if (release is not null && !manual && release.Version != _notifiedUpdate)
            {
                _notifiedUpdate = release.Version;
                _tray?.Notify(L.UpdateTitle(release.Version.ToString(3)), L.UpdateMessage);
            }
            RefreshUi();
            return release;
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            if (_updateTimer is not null)
                _updateTimer.Interval = UpdateRetryInterval;
            Log.Info($"Update check failed: {ex.Message}");
            if (manual)
                throw;
            return null;
        }
    }

    private void OpenUpdate(ReleaseInfo release) =>
        Updates.UpdateDialog.ShowSingle(release, About.AboutWindow.DisplayVersion, OpenUrl, () => Shutdown());

    // ---------- History ----------

    private void SaveHistory()
    {
        if (!_settings.BatteryHistory || !_history.IsDirty || _estimateSaveTimer is null)
            return; // demo mode has no save timer: its fake readings are never written
        try
        {
            _historyStore.Save(_history.Snapshot(markSaved: true));
        }
        catch (Exception ex)
        {
            _history.MarkDirty(); // try again on the next save
            Log.Error($"Could not save the battery history to {_historyStore.Path}.", ex);
        }
    }

    private void ClearHistory()
    {
        _history.Clear();
        DeleteHistoryFile();
        Log.Info("Battery history cleared.");
    }

    private void DeleteHistoryFile()
    {
        try
        {
            _historyStore.Delete();
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            Log.Error($"Could not delete {_historyStore.Path}.", ex);
        }
    }

    // ---------- Report a problem ----------

    /// <summary>Saves a diagnostics report, shows it in Explorer and opens a pre-filled GitHub issue.</summary>
    private void ReportProblem()
    {
        var answer = MessageBox.Show(L.ReportIntro + "\n\n" + L.ReportPrivacy, L.ReportTitle,
            MessageBoxButton.OKCancel, MessageBoxImage.Information);
        if (answer != MessageBoxResult.OK)
            return;

        SaveDiagnostics();
        var title = Uri.EscapeDataString("Problem: ");
        var body = Uri.EscapeDataString(
            "**What happened?**\n\n\n**Which device (brand and model)?**\n\n\n" +
            $"---\nBatTray {About.AboutWindow.DisplayVersion} · Windows {Environment.OSVersion.Version}\n" +
            "_Please attach the diagnostics report BatTray saved (drag the file here)._");
        OpenUrl($"{About.AboutWindow.RepositoryUrl}/issues/new?title={title}&body={body}");
    }

    private static void OpenUrl(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error($"Could not open {url}.", ex);
        }
    }

    private void SaveDiagnostics()
    {
        try
        {
            DiagnosticsReport.RevealInExplorer(DiagnosticsReport.Write(_providers, _devices));
        }
        catch (Exception ex)
        {
            Log.Error("Could not write the diagnostics report.", ex);
        }
    }

    private void CustomizeDevices() =>
        CustomizeWindow.ShowSingle(_settings.Order(_rawDevices), id => _settings.CustomizationFor(id), SaveCustomization,
            ids => UpdateSettings(s => s.WithOrder(ids)),
            () => _settings.LowBatteryAlerts ? _settings.CriticalThreshold : null);

    private void SaveCustomization(string deviceId, DeviceCustomization? customization)
    {
        _settings = _settings.WithCustomization(deviceId, customization);
        SaveSettings();
        DeviceIconProvider.DeleteUnused(_settings.Customizations.Values);
        Log.Info(customization is null || customization.IsEmpty
            ? $"Customization of {deviceId} reset."
            : $"Device {deviceId} customized (name: {customization.Name ?? "default"}, icon: {customization.Icon ?? "default"}).");
        RebuildDevices();
        RefreshUi();
    }

    private void SaveSettings()
    {
        try
        {
            _settingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            Log.Error($"Could not save settings to {_settingsStore.Path}.", ex);
        }
    }

    private static async Task ListDevicesAsync(bool demo)
    {
        Log.Info("--list-devices: querying every provider once.");
        foreach (var provider in CreateProviders(demo, estimator: null))
        {
            using (provider)
            {
                try
                {
                    var devices = await provider.GetDevicesAsync();
                    Log.Info($"[{provider.Name}] {devices.Count} device(s) with battery data.");
                    foreach (var d in devices)
                        Log.Info($"  {d.Name} | {d.Kind} | {d.BatteryPercent?.ToString() ?? "?"}% | {d.Id}");
                    if (provider is IDiagnosticsSource diagnostics)
                    {
                        foreach (var line in diagnostics.DescribeDevices())
                            Log.Info($"  · {line}");
                    }
                }
                catch (Exception ex)
                {
                    Log.Error($"[{provider.Name}] failed.", ex);
                }
            }
        }
    }

    /// <summary>Run by the uninstaller: removes the start-with-Windows entry and closes running instances.</summary>
    private static void UninstallCleanup()
    {
        Log.Info("--uninstall-cleanup: removing start-with-Windows entry and closing BatTray.");
        AutoStart.SetEnabled(false);

        // Only close copies of this same executable: never an unrelated process that happens to be called "BatTray".
        var self = Environment.ProcessId;
        var ownPath = Environment.ProcessPath;
        foreach (var process in System.Diagnostics.Process.GetProcessesByName("BatTray").Where(p => p.Id != self))
        {
            try
            {
                if (ownPath is null || !string.Equals(process.MainModule?.FileName, ownPath, StringComparison.OrdinalIgnoreCase))
                    continue;
                process.Kill();
                process.WaitForExit(3000);
            }
            catch (Exception ex)
            {
                Log.Error($"Could not close BatTray process {process.Id}.", ex);
            }
        }
    }

    private static bool HasFlag(string[] args, string flag) =>
        args.Any(a => a.Equals(flag, StringComparison.OrdinalIgnoreCase));

    private static AnchorMode ParseMode(string[] args)
    {
        var index = Array.FindIndex(args, a => a.Equals("--mode", StringComparison.OrdinalIgnoreCase));
        if (index >= 0 && index + 1 < args.Length &&
            Enum.TryParse<AnchorMode>(args[index + 1], ignoreCase: true, out var mode))
        {
            return mode;
        }
        return AnchorMode.Child;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Unhandled exception on the UI thread.", e.Exception);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _monitor?.Dispose();
        _estimateSaveTimer?.Stop();
        _updateTimer?.Stop();
        _usage?.Dispose();
        SaveEstimates(onlyIfDirty: true);
        SaveHistory();
        _hotkey?.Dispose();
        _sessionClose?.Dispose();
        foreach (var provider in _providers)
            provider.Dispose();
        _buttonsProbe?.Dispose();
        _watcher?.Dispose();
        _widgets?.Dispose();
        _tray?.Dispose();
        _menuPresenter?.Dispose();
        _panel?.CloseForShutdown();
        _theme?.Dispose();
        if (_singleInstance is not null)
        {
            try { _singleInstance.ReleaseMutex(); } catch (ApplicationException) { }
            _singleInstance.Dispose();
        }
        Log.Info("BatTray closed.");
        base.OnExit(e);
    }
}
