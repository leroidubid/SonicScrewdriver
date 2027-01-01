using System.Windows;
using SonicScrewdriver.Actions;
using SonicScrewdriver.Audio;
using SonicScrewdriver.Automation;
using SonicScrewdriver.Bindings;
using SonicScrewdriver.Cli;
using SonicScrewdriver.Input;
using SonicScrewdriver.Interop;
using SonicScrewdriver.Localization;
using SonicScrewdriver.Media;
using SonicScrewdriver.Settings;
using SonicScrewdriver.UI;
using SonicScrewdriver.Update;

namespace SonicScrewdriver;

public partial class App : Application
{
    private const string MutexName = @"Local\SonicScrewdriver.SingleInstance";
    private const string ShowEventName = @"Local\SonicScrewdriver.Show";

    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private RegisteredWaitHandle? _showWait;

    private SettingsStore _store = null!;
    private AppSettings _settings = null!;
    private volatile BindingResolver _resolver = new(Array.Empty<KeyBinding>());
    private volatile KeyDecider _decider = new(KeyRemapMap.Empty, _ => null);
    private AudioSessionService _audio = null!;
    private ActionDispatcher _dispatcher = null!;
    private MediaSessionService _media = null!;
    private OsdWindow _osd = null!;
    private KeyboardHook? _hook;
    private HotkeyRegistry? _modeHotkey;
    private readonly HotkeyRegistry _hotkeys = new(); // free hotkeys and named actions; the mode toggle has its own
    private FreeHotkeyMap _freeMap = FreeHotkeyMap.Empty;
    private MuteAll _muteAll = null!;
    private LimitEnforcer _enforcer = null!;
    private readonly System.Windows.Threading.DispatcherTimer _quietTimer = new() { Interval = TimeSpan.FromSeconds(60) }; // quiet hours: the clock moves slowly
    private DuckingEngine _ducking = null!;
    private DuckingEngine _streamer = null!;
    private LoudnessLeveler _leveler = null!;
    private DuckLedger _ledger = null!;
    private MicrophoneMeter? _micMeter;
    private readonly System.Windows.Threading.DispatcherTimer _streamTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly System.Windows.Threading.DispatcherTimer _levelTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly System.Windows.Threading.DispatcherTimer _duckTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private MicrophoneService? _mic;
    private readonly MicMuteGuard _micGuard = new();
    private readonly DevicePriorityPolicy _devicePriority = new();
    private readonly System.Windows.Threading.DispatcherTimer _priorityTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private RoutingApplier _routing = null!;
    private readonly MicGate _micGate = new();
    private readonly DeviceNotifier _deviceNotifier = new();
    private readonly MicGate _micGate2 = new(); // swap mode: the second cable, for the target app
    private System.Diagnostics.Process? _watchdog;
    private bool _micDefaultOnCable;
    private readonly System.Windows.Threading.DispatcherTimer _isolateTimer = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private bool _isolating;
    private int _isolateVk;
    private RoutingApplier _micRouting = null!;
    private AppMicMute _appMic = null!;
    private bool _appMicBusy;
    private readonly System.Windows.Threading.DispatcherTimer _appMicTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private string _micTargetApplied = "";
    private readonly System.Windows.Threading.DispatcherTimer _routeTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly ProfileTriggers _profileTriggers = new();
    private readonly System.Windows.Threading.DispatcherTimer _profileRetry = new() { Interval = TimeSpan.FromSeconds(10) };
    private readonly ProfileRetry _retry = new();
    private readonly System.Windows.Threading.DispatcherTimer _limitTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly AutoCompetitive _autoMode = new();
    private readonly System.Windows.Threading.DispatcherTimer _autoTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private TrayIcon? _tray;
    private FlyoutWindow? _flyout;
    private SettingsWindow? _settingsWindow;
    private CommandRunner _runner = null!;
    private System.Windows.Interop.HwndSource? _commandWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Loc.Init("auto"); // until the settings are read (command line messages follow the Windows language)

        // Errors outside the UI thread cannot be cancelled: write them to the log (the process may still end).
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex) ErrorLog.Default.Write("Unhandled", ex);
            try { if (_micGate.Active) { RestoreRealMic(); System.Media.SystemSounds.Hand.Play(); Thread.Sleep(400); } } catch (Exception) { }
        };

        // The watcher of the microphone relay (the same exe): it never shows anything and ends with the app it watches.
        if (RelayWatchdog.TryParse(e.Args, out var watchedPid, out var watchedMic))
        {
            RelayWatchdog.Run(watchedPid, watchedMic);
            Shutdown();
            return;
        }
        TaskScheduler.UnobservedTaskException += (_, args) => { ErrorLog.Default.Write("Task", args.Exception); args.SetObserved(); };

        // A command line call (--set, --mute, ...) is parsed first: it never starts a second instance.
        // Started by a portable update: the previous process must end before this one takes the single-instance mutex.
        var afterUpdate = UpdateRelaunch.TryParse(e.Args, out var previousPid);
        if (afterUpdate) UpdateRelaunch.WaitAndClean(previousPid);

        if (!afterUpdate && CommandLine.LocalAnswer(e.Args, UpdateService.CurrentVersion) is { } answer)
        {
            CommandChannel.Print(answer, toOutput: true);
            Shutdown((int)ExitCode.Ok);
            return;
        }

        Command? command = null;
        if (!afterUpdate && CommandLine.IsCommand(e.Args))
        {
            command = CommandLine.Parse(e.Args, out var usageError);
            if (command is null)
            {
                CommandChannel.Print(usageError);
                Shutdown((int)ExitCode.Usage);
                return;
            }
        }

        if (command is not null)
        {
            var code = CommandChannel.Send(command.ToArgs());
            if (CommandLine.Describe(code, command) is { } message) CommandChannel.Print(message);
            Shutdown((int)code);
            return;
        }

        _mutex = new Mutex(true, MutexName, out var isFirst);
        if (!isFirst)
        {
            // Already running: ask the first instance to show its flyout, then quit.
            // This process was just launched by the user, so it may hand foreground rights to the first instance.
            NativeMethods.AllowSetForegroundWindow(NativeMethods.ASFW_ANY);
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch (Exception) { }
            _mutex.Dispose();
            _mutex = null;
            Shutdown();
            return;
        }

        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showEvent,
            (_, _) => Dispatcher.BeginInvoke(ShowFlyout), null, Timeout.Infinite, false);

        try
        {
            StartServices();
        }
        catch (Exception ex)
        {
            // Never linger as an invisible process holding the single-instance mutex.
            MessageBox.Show(Loc.F("Sonic Screwdriver could not start: {0}", ex.Message), "Sonic Screwdriver", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        // Only once startup succeeded: keep running through unexpected UI exceptions.
        DispatcherUnhandledException += (_, args) =>
        {
            ErrorLog.Default.Write("UI thread", args.Exception);
            args.Handled = true;
        };

        // Once startup settles, give unused memory back to Windows.
        Dispatcher.BeginInvoke(MemoryTrim.Trim, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

        RunFirstSetupIfNeeded(); // before the update check: the wizard may switch it on
        if (_settings.CheckUpdatesAtStart) _ = CheckUpdateLaterAsync();
    }

    private ReleaseInfo? _availableUpdate;

    /// <summary>Opt-in: one request 30 s after the start (never in competitive mode), and a notification when a newer release exists.</summary>
    private async Task CheckUpdateLaterAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30));
            if (_settings.CompetitiveMode || !_settings.CheckUpdatesAtStart) return;
            var release = await new UpdateService().CheckAsync();
            if (release is null || release.Version.ToString() == _settings.SkippedUpdateVersion) return;
            _availableUpdate = release;
            if (_tray is not null) _tray.UpdateText = Loc.F("Update {0} available", release.Version);
            _tray?.Notify(Loc.T("Update available"), Loc.F("Version {0} is available. Install it from the tray menu.", release.Version));
        }
        catch (UpdateException) { /* offline or rate-limited: the manual button reports it */ }
        catch (Exception ex) { ErrorLog.Default.Write("Update check", ex); }
    }

    private void StartServices()
    {
        _store = new SettingsStore(SettingsStore.DefaultPath);
        _noSettingsFile = !System.IO.File.Exists(SettingsStore.DefaultPath);
        _settings = _store.Load();
        Loc.Init(_settings.Language);
        ThemeManager.Apply(_settings.Theme); // before any window is built
        _settings.StartWithWindows = StartupRegistration.IsEnabled(); // the installer may have set it
        ProcessInfo.Minimal = _settings.CompetitiveMode; // before any session is listed
        RebuildDecider();

        _audio = new AudioSessionService();
        _osd = new OsdWindow();
        _media = new MediaSessionService();
        _dispatcher = new ActionDispatcher(_audio, _media, new ForegroundProcess(), _osd);
        _dispatcher.CycleDeviceIds = _settings.CycleDeviceIds;
        _tray = new TrayIcon();
        _tray.DefaultDevice = () => _audio.GetDevices().FirstOrDefault(d => d.IsDefault);
        _tray.MuteAllState = () => _settings.CompetitiveMode ? null : _muteAll.Active && !_muteAll.Solo;
        _tray.MuteAllRequested += (_, _) => ToggleMuteAll();
        _tray.SaveProfileRequested += (_, _) => SaveCurrentAsProfile();
        _tray.SetShortcuts(ShortcutLines(_settings));
        _tray.ProfileNames = () => _settings.Profiles.Select(p => p.Name).ToList();
        _tray.ProfileRequested += (_, name) => ApplyProfile(name);
        _tray.OpenFlyoutRequested += (_, _) => ShowFlyout();
        _tray.OpenSettingsRequested += (_, _) => OpenSettings();
        _tray.SetupRequested += (_, _) => RequestSetup();
        _tray.ExitRequested += (_, _) => Shutdown();
        _tray.CompetitiveModeToggled += (_, on) => SetCompetitive(on, notify: false);
        _tray.WheelScrolled += (_, notches) =>
        {
            var step = WheelVolume.Step(NativeMethods.IsKeyDown(0x10)); // Shift: the tray has no keyboard focus
            var v = Math.Clamp(_audio.MasterVolume + notches * (float)(step / 100), 0f, 1f);
            _audio.MasterVolume = v;
            if (v > 0) _audio.MasterMuted = false;
            _osd.Show(null, Loc.T("Master volume"), $"{(int)MathF.Round(v * 100)} %");
            _tray.RefreshTip();
        };

        _muteAll = new MuteAll(_audio);
        _audio.SessionsChanged += (_, _) => { if (_muteAll.HasWaiting) Dispatcher.BeginInvoke(() => { if (!_settings.CompetitiveMode) _muteAll.RetryPending(); }); };
        _routing = new RoutingApplier(new AudioPolicyRouter(), () => _settings.CompetitiveMode);
        _micRouting = new RoutingApplier(new AudioPolicyRouter(AudioFlow.Capture), () => _settings.CompetitiveMode);
        _appMic = new AppMicMute(new AudioPolicyRouter(AudioFlow.Capture));
        _appMicTimer.Tick += (_, _) => RefreshAppMic();
        _enforcer = new LimitEnforcer(_audio, () => _settings.CompetitiveMode);
        _profileRetry.Tick += (_, _) =>
        {
            _profileRetry.Stop();
            _retry.Run(_audio, () => _settings.CompetitiveMode);
        };
        _isolateTimer.Tick += (_, _) =>
        {
            if (Interop.NativeMethods.IsKeyDown(_isolateVk)) return;
            _isolateTimer.Stop();
            SetIsolated(false);
        };
        _routeTimer.Tick += (_, _) =>
        {
            _routeTimer.Stop();
            if (_settings.RoutingRules.Count > 0)
                _routing.Apply(_settings.RoutingRules, _audio.GetDevices().Select(d => d.Id).ToList(), _audio.GetProcessIds);
            if (MicTargetRule() is { } micRule)
                _micRouting.Apply(new[] { micRule }, CaptureDevices.List().Select(d => d.Id).ToList(), Automation.ProcessNames.PidsOf);
        };
        _priorityTimer.Tick += (_, _) =>
        {
            _priorityTimer.Stop();
            ApplyDevicePriorityNow();
        };
        _ledger = new DuckLedger(_audio); // shared: levels always come back to what the user had
        _ledger.WaitingChanged += UpdateLedgerWatch;
        _ducking = new DuckingEngine(_audio, () => _settings.Ducking, _ledger, blocked: () => _settings.CompetitiveMode);
        _duckTimer.Tick += (_, _) => _ducking.Tick(Environment.TickCount64);
        _streamer = new DuckingEngine(_audio, () => _settings.Streamer.ToDucking(), _ledger, () => _micMeter?.Peak(), () => _settings.CompetitiveMode);
        _streamTimer.Tick += (_, _) => _streamer.Tick(Environment.TickCount64);
        _leveler = new LoudnessLeveler(_audio, () => _settings.Leveling, _ledger, () => _settings.CompetitiveMode);
        _levelTimer.Tick += (_, _) => _leveler.Tick(Environment.TickCount64);
        _limitTimer.Tick += (_, _) => { _limitTimer.Stop(); _enforcer.Enforce(); EnforceQuietHours(); };
        _quietTimer.Tick += (_, _) => EnforceQuietHours();
        _runner = new CommandRunner(_audio, () => _settings.CompetitiveMode, on => SetCompetitive(on, notify: true))
        {
            ToggleMuteAll = ToggleMuteAll,
            MuteOthers = exe => { _muteAll.Restore(); ToggleMuteAll(exe); },
            UnmuteAll = () => { if (_muteAll.Active) ToggleMuteAll(_muteAll.Solo ? "" : null); },
            ApplyProfile = ApplyProfile,
            ToggleMic = ToggleMic,
            SetMic = SetMic,
            ToggleOption = ToggleOption,
            ForegroundExe = new ForegroundProcess().GetForegroundExe,
            CycleDeviceIds = () => _settings.CycleDeviceIds,
        };
        _commandWindow = CommandChannel.CreateServer(args => CommandLine.Parse(args, out _) is { } c ? _runner.Run(c) : ExitCode.Usage);

        _hotkeys.Pressed += OnHotkey;
        _hook = new KeyboardHook(() => _decider, OnMediaAction, id => Dispatcher.BeginInvoke(() => OnActionHotkey(id)));
        ApplyMode(runtimeChange: false);

        // RegisterHotKey, not the keyboard hook: it keeps working while competitive mode has uninstalled the hook.
        _modeHotkey = new HotkeyRegistry();
        _modeHotkey.Pressed += _ => SetCompetitive(!_settings.CompetitiveMode, notify: true);
        RegisterModeHotkey();

        _autoTimer.Tick += (_, _) => PollAutoPrograms();
        PollAutoPrograms();

        if (_store.Unreadable) _tray.Notify("Sonic Screwdriver", Loc.T("Settings file is in use: the last saved settings are used for now."));
        if (_store.RecoveredFromCorruption)
            _tray.Notify("Sonic Screwdriver", _store.RestoredLastGood
                ? Loc.T("Settings file was unreadable: the last working settings were restored (backup in settings.json.bak).")
                : Loc.T("Settings file was unreadable: defaults restored (backup in settings.json.bak)."));
    }

    /// <summary>
    /// Applies competitive mode. When on, nothing that an anti-cheat could flag runs: no keyboard hook (so no
    /// shortcuts), no OSD, no wheel registration on the tray icon, and no lookups of other processes.
    /// </summary>
    private void ApplyMode(bool runtimeChange = true)
    {
        var on = _settings.CompetitiveMode;
        ProcessInfo.Minimal = on;
        _osd.Enabled = !on;
        _osd.Configure(_settings.OsdEnabled, _settings.OsdSeconds);
        _tray!.WheelEnabled = !on;
        _tray.SetCompetitive(on);
        if (on) { _hook!.Dispose(); _muteAll.Restore(); _profileRetry.Stop(); _retry.Clear(); }
        else InstallHook();
        ApplyHotkeys();
        // Start the session list over: drops process handles when entering the mode, rediscovers names and icons when leaving it.
        if (runtimeChange) _audio.Reset();
        ApplyLimits();
        ApplyRouting();
        ApplyDevicePriority();
        ApplyMicrophone();
        ApplyMicGate();
        ApplyDucking();
        ApplyStreamer();
        ApplyLeveling();
        ApplyAppMic();
        ApplyDeviceNotify();
        UpdateLedgerWatch();
        _settingsWindow?.FollowLiveMode(on); // the settings box follows a toggle made while the window is open
    }

    /// <summary>
    /// Streamer mode watches the peak level of the default microphone: the meter and its 100 ms timer exist only while the
    /// mode is on, an app is ticked and competitive mode is off; otherwise the lowered apps are restored and nothing runs.
    /// </summary>
    private void ApplyStreamer()
    {
        if (_settings.Streamer.Active && !_settings.CompetitiveMode)
        {
            _micMeter ??= new MicrophoneMeter();
            if (!_streamTimer.IsEnabled) _streamTimer.Start();
            return;
        }
        _streamTimer.Stop();
        _streamer.Restore();
        _micMeter?.Dispose();
        _micMeter = null;
    }

    /// <summary>
    /// Ducking watches the peak level of the voice apps, which needs a timer: it runs only while ducking is on, competitive
    /// mode is off and a voice app has a session. Session events re-check that; when it stops, lowered apps come back.
    /// </summary>
    private void ApplyDucking()
    {
        _audio.SessionsChanged -= OnDuckingEvent;
        var cfg = _settings.Ducking;
        if (!cfg.Enabled || _settings.CompetitiveMode)
        {
            StopDucking();
            return;
        }
        _audio.SessionsChanged += OnDuckingEvent;
        UpdateDuckTimer();
    }

    /// <summary>Loudness leveling reads the peak level of every app: its timer runs only while it is on and competitive mode is off; turning it off gives the levels back.</summary>
    private void ApplyLeveling()
    {
        if (_settings.Leveling.Enabled && !_settings.CompetitiveMode)
        {
            if (!_levelTimer.IsEnabled) _levelTimer.Start();
            return;
        }
        _levelTimer.Stop();
        _leveler.Restore();
    }

    /// <summary>
    /// "Microphone per app" starts unmuted: whatever was muted is put back (settings changed, competitive mode, start), and routing left
    /// by a crash on the chosen apps is undone. Nothing runs while it is off.
    /// </summary>
    private void ApplyAppMic()
    {
        _appMicTimer.Stop();
        _appMic.Unmute();
        if (!_settings.AppMicMuteEnabled || _settings.CompetitiveMode || _settings.AppMicMuteApps.Count == 0) return;
        var silent = AppMicEndpoint.Candidates(_settings).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        AppMicMute.ReleaseStale(new AudioPolicyRouter(AudioFlow.Capture), _settings.AppMicMuteApps, silent, Automation.ProcessNames.PidsOf);
    }

    /// <summary>Shortcut: cuts the microphone for the chosen apps, or gives it back. An app already recording keeps its stream until it reopens the microphone.</summary>
    private async void ToggleAppMic()
    {
        if (_appMicBusy || !_settings.AppMicMuteEnabled || _settings.CompetitiveMode || _settings.AppMicMuteApps.Count == 0) return;
        var names = string.Join(", ", _settings.AppMicMuteApps.Select(AppLabel));
        if (_appMic.Muted)
        {
            _appMicTimer.Stop();
            _appMic.Unmute();
            _osd.Show(null, names, Loc.T("Microphone unmuted (rejoin the call)"));
            return;
        }
        _appMicBusy = true;
        try
        {
            var settings = _settings;
            var silent = await Task.Run(() => AppMicEndpoint.Find(settings)); // records 0.3 s from a candidate to be sure it is silent
            if (_settings.CompetitiveMode || !_settings.AppMicMuteEnabled || _appMic.Muted) return;
            if (silent is null)
            {
                _osd.Show(null, Loc.T("Microphone per app"), Loc.T("No silent input available"));
                return;
            }
            _appMic.Mute(_settings.AppMicMuteApps, silent.Value.Id, Automation.ProcessNames.PidsOf);
            _appMicTimer.Start();
            _osd.Show(null, names, _appMic.Routed.Count == 0 ? Loc.T("Microphone muted (when it starts)") : Loc.T("Microphone muted (rejoin the call)"));
        }
        finally { _appMicBusy = false; }
    }

    /// <summary>While muted: an app that started since gets routed too (before it opens its microphone, so it applies at once).</summary>
    private void RefreshAppMic()
    {
        if (!_appMic.Muted || _appMicBusy) return;
        if (_settings.CompetitiveMode || !_settings.AppMicMuteEnabled) { _appMicTimer.Stop(); _appMic.Unmute(); return; }
        var current = _appMic.SilentId;
        if (current is not null) _appMic.Mute(_settings.AppMicMuteApps, current, Automation.ProcessNames.PidsOf);
    }

    private string AppLabel(string exe)
    {
        var running = _audio.GetApps().FirstOrDefault(a => string.Equals(a.ExeName, exe, StringComparison.OrdinalIgnoreCase));
        return running is null ? (exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe[..^4] : exe) : running.DisplayName;
    }

    /// <summary>
    /// An app that had no session when its level was given back is waited for (a few minutes): session changes are
    /// observed only while one is waiting and competitive mode is off, and bring its level back when it returns.
    /// </summary>
    private void UpdateLedgerWatch()
    {
        _audio.SessionsChanged -= OnLedgerEvent;
        if (_ledger.HasWaiting && !_settings.CompetitiveMode) _audio.SessionsChanged += OnLedgerEvent;
    }

    // Any thread: the retry itself runs on the UI thread.
    private void OnLedgerEvent(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => { if (!_settings.CompetitiveMode) _ledger.RetryPending(); });

    private void StopDucking()
    {
        _duckTimer.Stop();
        _ducking.Restore();
    }

    private void UpdateDuckTimer()
    {
        if (_settings.CompetitiveMode || !_settings.Ducking.Enabled) { StopDucking(); return; } // a queued call from before the switch
        var voiceRunning = _settings.Ducking.AppList.Any(a => a.Voice && _audio.GetProcessIds(a.ExeName).Count > 0);
        if (voiceRunning) { if (!_duckTimer.IsEnabled) _duckTimer.Start(); }
        else StopDucking();
    }

    // Any thread: re-check on the UI thread whether a voice app still has a session.
    private void OnDuckingEvent(object? sender, EventArgs e) => Dispatcher.BeginInvoke(UpdateDuckTimer);

    /// <summary>
    /// The microphone is opened only while a microphone feature is configured (the shortcut or the mixer section) and
    /// competitive mode is off; it then follows the microphone through Windows notifications (tray icon, mixer).
    /// </summary>
    private void ApplyMicrophone()
    {
        var wanted = !_settings.CompetitiveMode && (!string.IsNullOrWhiteSpace(_settings.MicMuteHotkey) || _settings.MicrophoneInMixer);
        if (!wanted)
        {
            // Entering competitive mode: a microphone muted by the shortcut would stay muted with no icon and no shortcut.
            if (_settings.CompetitiveMode && _micGuard.MutedByApp)
            {
                var temporary = _mic is null ? new MicrophoneService() : null;
                try { _micGuard.ReleaseIfMutedByApp((IMicrophone?)_mic ?? temporary!); }
                finally { temporary?.Dispose(); }
            }
            if (_mic is not null) { _mic.Changed -= OnMicChanged; _mic.Dispose(); _mic = null; }
            _tray?.SetMicMuted(false);
            return;
        }
        if (_mic is null)
        {
            _mic = new MicrophoneService();
            _mic.Changed += OnMicChanged;
        }
        _tray?.SetMicMuted(_mic.Available && _mic.Muted);
    }

    // Any thread (Windows notification): hop to the UI thread to read the microphone.
    private void OnMicChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        if (_mic is null) return;
        _tray?.SetMicMuted(_mic.Available && _mic.Muted);
        _flyout?.NotifyMicrophoneChanged();
    });

    /// <summary>Mutes or unmutes the default microphone; false when there is none. Works without the observer too (one-shot).</summary>
    /// <summary>
    /// The microphone isolation. While it is configured, the real microphone is relayed to the cable all the time, so every app
    /// that records from the cable's output hears it. Holding the shortcut (or switching it on) pauses that relay: only the
    /// target app, which records from the real microphone directly, still hears it.
    /// </summary>
    private void OnMicIsolateKey()
    {
        if (!_micGate.Active) return;
        if (!_settings.MicGateHold) { SetIsolated(!_isolating); return; }
        if (_isolating) return;
        _isolateVk = Hotkey.TryParse(_settings.MicGateHotkey, out var chord, allowBare: true) ? chord.VirtualKey : 0;
        SetIsolated(true);
        if (_isolateVk != 0) _isolateTimer.Start(); // a chord gives no key-up: the key is watched until it is released
    }

    private void SetIsolated(bool on)
    {
        _isolating = on;
        _micGate.Paused = on;
        if (_micGate2.Active) _micGate2.Paused = !on;
        var app = _settings.MicGateTargetExe.Length > 0 ? _settings.MicGateTargetExe : Loc.T("one app");
        _osd.Show(null, Loc.T("Microphone"), on ? Loc.F("Only {0} hears you", app) : Loc.T("Everyone hears you"));
    }

    /// <summary>(Re)starts the relay from the settings: never in competitive mode, never half configured.</summary>
    private void ApplyMicGate()
    {
        EnsureVoicemeeter();
        _isolateTimer.Stop();
        _isolating = false;
        _micGate.Stop();
        _micGate2.Stop();
        if (StartRelay())
        {
            if (_settings.MicGateCableOutId.Length > 0) _micDefaultOnCable |= AudioPolicy.SetDefaultDevice(_settings.MicGateCableOutId);
            else RestoreRealMic();
        }
        else RestoreRealMic();
        SyncWatchdog();
        AnnounceRelay();
    }

    private string? _relayAnnounced;

    /// <summary>
    /// Says on screen what the relay did when it starts, stops or changes the default microphone (not on every save): the relay is on
    /// and which microphone is now the Windows default, or off and the real microphone is the default again.
    /// </summary>
    private void AnnounceRelay()
    {
        var on = _micGate.Active;
        var state = on ? "on:" + _settings.MicGateCableOutId : "off";
        if (_relayAnnounced == state || (_relayAnnounced is null && !on)) { _relayAnnounced = state; return; }
        _relayAnnounced = state;
        string detail;
        if (on) detail = _settings.MicGateCableOutName.Length > 0 ? Loc.F("On. Default microphone: {0}", _settings.MicGateCableOutName) : Loc.T("On");
        else detail = _settings.MicGateSourceName.Length > 0 ? Loc.F("Off. Default microphone: {0}", _settings.MicGateSourceName) : Loc.T("Off");
        _osd.Show(null, Loc.T("Microphone relay"), detail);
    }

    /// <summary>The relay uses Voicemeeter's cables: start Voicemeeter when it was closed (in the background, nothing else is changed).</summary>
    private void EnsureVoicemeeter()
    {
        var usesVoicemeeter = new[] { _settings.MicGateDeviceName, _settings.MicGateTargetCableName, _settings.MicGateCableOutName, _settings.MicGateTargetMicName }
            .Any(n => n.Contains("Voicemeeter", StringComparison.OrdinalIgnoreCase));
        if (_settings.CompetitiveMode || _settings.MicRelayEnabled != true || !usesVoicemeeter || VoicemeeterSetup.IsRunning()) return;
        Task.Run(() =>
        {
            try
            {
                var folder = VoicemeeterRemote.FindFolder();
                using var remote = VoicemeeterRemote.TryLoad();
                if (folder is not null && remote is not null) VoicemeeterSetup.StartIfNeeded(remote, VoicemeeterSetup.PreferredRunType(folder), running: false);
            }
            catch (Exception ex) { ErrorLog.Default.Write("Voicemeeter start", ex); }
        });
    }

    /// <summary>Puts the real microphone back as the Windows default when the relay had made the cable the default.</summary>
    private void RestoreRealMic()
    {
        if (_micDefaultOnCable && _settings.MicGateSourceId.Length > 0) AudioPolicy.SetDefaultDevice(_settings.MicGateSourceId);
        _micDefaultOnCable = false;
    }

    /// <summary>The watcher runs exactly while the relay does.</summary>
    private void SyncWatchdog()
    {
        if (_micGate.Active)
        {
            if (_watchdog is null || _watchdog.HasExited) _watchdog = RelayWatchdog.Spawn(Environment.ProcessId, _settings.MicGateSourceId);
        }
        else if (_watchdog is not null)
        {
            try { _watchdog.Kill(); } catch (Exception) { }
            _watchdog = null;
        }
    }

    private bool StartRelay()
    {
        if (_settings.CompetitiveMode || _settings.MicRelayEnabled != true || string.IsNullOrWhiteSpace(_settings.MicGateHotkey)
            || _settings.MicGateSourceId.Length == 0 || _settings.MicGateDeviceId.Length == 0) return false;
        if (!_micGate.Start(_settings.MicGateDeviceId, _settings.MicGateSourceId, out var error))
        {
            _tray?.Notify("Sonic Screwdriver", Loc.F("Microphone relay: {0}", error));
            return false;
        }
        if (!_settings.MicGateSwap) return true;
        if (_settings.MicGateTargetCableId.Length == 0 || !_micGate2.Start(_settings.MicGateTargetCableId, _settings.MicGateSourceId, out error))
        {
            _micGate.Stop();
            _tray?.Notify("Sonic Screwdriver", Loc.F("Microphone relay: {0}", _settings.MicGateTargetCableId.Length == 0 ? Loc.T("choose the second cable.") : error));
            return false;
        }
        _micGate2.Paused = true; // swap mode: the target app hears you only while the shortcut is held
        return true;
    }

    /// <summary>Mutes or unmutes the default microphone to a given state (command line); false when there is none.</summary>
    private bool SetMic(bool muted)
    {
        var temporary = _mic is null ? new MicrophoneService() : null;
        try
        {
            var mic = _micGuard.Wrap((IMicrophone?)_mic ?? temporary!);
            if (!mic.Available) return false;
            if (mic.Muted != muted) mic.Muted = muted; // an unchanged state is not recorded as muted by the app
            _osd.Show(null, mic.Name, muted ? Loc.T("Microphone muted") : Loc.T("Microphone unmuted"));
            _tray?.SetMicMuted(_mic is not null && muted);
            return true;
        }
        finally { temporary?.Dispose(); }
    }

    private bool ToggleMic()
    {
        var temporary = _mic is null ? new MicrophoneService() : null;
        try
        {
            var muted = MicrophoneToggle.Toggle(_micGuard.Wrap((IMicrophone?)_mic ?? temporary!));
            if (muted is null) return false;
            _osd.Show(null, (_mic ?? temporary)!.Name, muted.Value ? Loc.T("Microphone muted") : Loc.T("Microphone unmuted"));
            _tray?.SetMicMuted(_mic is not null && muted.Value);
            return true;
        }
        finally { temporary?.Dispose(); }
    }

    /// <summary>
    /// The output priority list is evaluated when devices come and go. The observer runs only while the list is on and
    /// not empty, and competitive mode is off; it starts with one evaluation.
    /// </summary>
    private void ApplyDevicePriority()
    {
        _audio.SessionsChanged -= OnPriorityEvent;
        _priorityTimer.Stop();
        _devicePriority.Reset();
        if (!_settings.DevicePriorityEnabled || _settings.DevicePriority.Count == 0 || _settings.CompetitiveMode) return;
        _audio.SessionsChanged += OnPriorityEvent;
        _priorityTimer.Start();
    }

    /// <summary>The device watcher runs while the setting is on and competitive mode is off.</summary>
    private void ApplyDeviceNotify()
    {
        _deviceNotifier.Notice -= OnDeviceNotice;
        _deviceNotifier.Stop();
        if (!_settings.NotifyDeviceChanges || _settings.CompetitiveMode) return;
        _deviceNotifier.Notice += OnDeviceNotice;
        _deviceNotifier.Start();
    }

    // Thread-pool thread: the display belongs to the UI thread.
    private void OnDeviceNotice(DeviceNotice notice) => Dispatcher.BeginInvoke(() =>
    {
        if (_settings.CompetitiveMode || !_settings.NotifyDeviceChanges) return;
        var detail = DeviceNoticeBatcher.Detail(notice) switch
        {
            "Output device connected" => Loc.T("Output device connected"),
            "Output device removed" => Loc.T("Output device removed"),
            "Input device connected" => Loc.T("Input device connected"),
            "Input device removed" => Loc.T("Input device removed"),
            "Default output changed" => Loc.T("Default output changed"),
            _ => Loc.T("Default input changed"),
        };
        _osd.Show(null, notice.Name, detail);
    });

    private void ApplyDevicePriorityNow()
    {
        var pick = _devicePriority.Apply(_audio, _settings.DevicePriority.Select(d => d.Id).ToList(), () => _settings.CompetitiveMode);
        if (pick is not null) _osd.Show(null, pick.Name, Loc.T("Default output (priority list)"));
    }

    // Any thread: wakes the UI thread, which evaluates once the burst of events is over.
    private void OnPriorityEvent(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => { if (!_settings.CompetitiveMode && !_priorityTimer.IsEnabled) _priorityTimer.Start(); });

    /// <summary>
    /// The routing rules are applied when an app's session appears. The observer runs only while there is a rule and
    /// competitive mode is off; it starts with one pass over the running apps.
    /// </summary>
    private void ApplyRouting()
    {
        _audio.SessionsChanged -= OnRoutingEvent;
        _routeTimer.Stop();
        _routing.Reset();
        _micRouting.Reset();
        if (_settings.CompetitiveMode) return;
        ReleaseMicTarget();
        if (_settings.RoutingRules.Count == 0 && MicTargetRule() is null) return;
        _audio.SessionsChanged += OnRoutingEvent;
        _routeTimer.Start();
    }

    /// <summary>The routing rule of the isolation's target app (it records from the real microphone), or null when none is set.</summary>
    private RoutingRule? MicTargetRule()
    {
        if (_settings.MicRelayEnabled != true || _settings.MicGateTargetExe.Length == 0) return null;
        if (_settings.MicGateSwap)
            return _settings.MicGateTargetMicId.Length > 0
                ? new RoutingRule(_settings.MicGateTargetExe, _settings.MicGateTargetMicId, _settings.MicGateTargetMicName)
                : null;
        return _settings.MicGateSourceId.Length > 0
            ? new RoutingRule(_settings.MicGateTargetExe, _settings.MicGateSourceId, _settings.MicGateSourceName)
            : null;
    }

    /// <summary>An app that is no longer the target goes back to the default microphone (the setting is kept by Windows).</summary>
    private void ReleaseMicTarget()
    {
        var current = MicTargetRule()?.ExeName ?? "";
        if (_micTargetApplied.Length > 0 && !string.Equals(_micTargetApplied, current, StringComparison.OrdinalIgnoreCase))
            foreach (var pid in Automation.ProcessNames.PidsOf(_micTargetApplied)) AudioPolicy.SetAppDevice(pid, null, AudioFlow.Capture);
        _micTargetApplied = current;
    }

    // Any thread: wakes the UI thread, which routes once the burst of events is over.
    private void OnRoutingEvent(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => { if (!_settings.CompetitiveMode && !_routeTimer.IsEnabled) _routeTimer.Start(); });

    /// <summary>
    /// Hands the maximum volumes to the audio service (sliders, shortcuts and commands use them at once). The watch that
    /// brings an app back under its maximum runs only while there is one and competitive mode is off.
    /// </summary>
    private void ApplyLimits()
    {
        _audio.Limits.Set(_settings.MaxVolumes);
        _audio.VolumesChanged -= OnLimitEvent;
        _audio.SessionsChanged -= OnLimitEvent;
        _limitTimer.Stop();
        _quietTimer.Stop();
        if (_settings.CompetitiveMode) return;
        var quiet = _settings.QuietHoursEnabled && (_settings.QuietHours.Count > 0 || _settings.QuietFollowNightLight);
        if (!_audio.Limits.Any && !quiet) return;
        _audio.VolumesChanged += OnLimitEvent; // the master volume notifies here too
        if (_audio.Limits.Any) _audio.SessionsChanged += OnLimitEvent;
        if (quiet) _quietTimer.Start();
        _enforcer.Enforce();
        EnforceQuietHours();
    }

    /// <summary>During quiet hours the master volume goes down to the cap when it is above it; outside them nothing is touched.</summary>
    private void EnforceQuietHours()
    {
        if (_settings.CompetitiveMode) return;
        float? lightCap = _settings.QuietFollowNightLight && NightLight.IsOn() == true ? _settings.QuietNightLightCap / 100f : null; // unreadable: manual windows only
        if (NightCap.Evaluate(DateTime.Now, _settings.QuietHoursEnabled, _settings.QuietHours, _audio.MasterVolume, lightCap) is { } cap) _audio.MasterVolume = cap;
    }

    // Any thread: only wakes the UI thread, which re-checks once the burst of events is over.
    private void OnLimitEvent(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => { if (!_settings.CompetitiveMode && !_limitTimer.IsEnabled) _limitTimer.Start(); });

    /// <summary>The bindings and key remaps become what the keyboard hook decides with (read on the hook thread).</summary>
    private void RebuildDecider()
    {
        _resolver = new BindingResolver(_settings.Bindings);
        var resolver = _resolver;
        _decider = new KeyDecider(KeyRemapMap.From(_settings.KeyRemaps.Select(r => (r.Action, r.Key))), mods => resolver.Resolve(mods));
    }

    private static IReadOnlyList<string> ShortcutLines(AppSettings s) =>
        ShortcutSummary.Lines(s.Bindings).Concat(ShortcutSummary.RemapLines(s.KeyRemaps)).Concat(ShortcutSummary.FreeLines(s.FreeHotkeys)).ToList();

    /// <summary>Mutes every app, or restores them; false when nothing is playing. The OSD (when on) says which.</summary>
    private bool ToggleMuteAll() => ToggleMuteAll(null);

    private bool ToggleMuteAll(string? keep)
    {
        _muteAll.Excluded = _settings.HiddenApps;
        var result = _muteAll.Toggle(keep);
        if (result is null && !string.IsNullOrEmpty(keep)) return false; // nothing else plays: nothing to say
        _osd.Show(null, Loc.T("Mute everything"), result is null && keep is null ? Loc.T("Nothing is playing.") : result == false ? Loc.T("Restored") : keep is null ? Loc.T("All apps muted") : Loc.T("Other apps muted"));
        return result is not null;
    }

    private void OnHotkey(string id)
    {
        if (id.StartsWith(ActionIds.FreePrefix, StringComparison.Ordinal) && int.TryParse(id.AsSpan(ActionIds.FreePrefix.Length), out var i) && i < _freeMap.Entries.Count)
            OnMediaAction(_freeMap.Entries[i].Binding, _freeMap.Entries[i].Action);
        else Dispatcher.BeginInvoke(() => OnActionHotkey(id));
    }

    private void OnActionHotkey(string id)
    {
        if (_settings.CompetitiveMode) return;
        if (id == ActionIds.MuteAll) ToggleMuteAll();
        else if (id == ActionIds.Mic) ToggleMic();
        else if (id == ActionIds.MicGate) OnMicIsolateKey();
        else if (id == ActionIds.AppMic) ToggleAppMic();
        else if (id.StartsWith(ActionIds.ProfilePrefix, StringComparison.Ordinal)) ApplyProfile(id[ActionIds.ProfilePrefix.Length..]);
        else if (id.StartsWith(ActionIds.TogglePrefix, StringComparison.Ordinal))
        {
            var option = id[ActionIds.TogglePrefix.Length..];
            if (!ToggleOption(option) && OptionToggles.Find(option) is { } toggle)
                _osd.Show(null, Loc.T(toggle.Label), Loc.T("The settings window is open: close it first."));
        }
    }

    /// <summary>
    /// Switches an option on or off from its shortcut, saves it and applies it at once. Ignored while the settings window is open
    /// (its Save would overwrite the change); the on-screen message says the new state.
    /// </summary>
    private bool ToggleOption(string id)
    {
        if (_settingsWindow is { IsLoaded: true } || OptionToggles.Find(id) is not { } toggle) return false;
        var on = OptionToggles.Flip(_settings, id) == true;
        switch (toggle.Id)
        {
            case "ducking": ApplyDucking(); break;
            case "streamer": ApplyStreamer(); break;
            case "leveling": ApplyLeveling(); break;
            case "quiet": ApplyLimits(); break;
            case "relay": ApplyHotkeys(); ApplyMicGate(); break;
            case "osd": _osd.Configure(_settings.OsdEnabled, _settings.OsdSeconds); break;
        }
        _osd.Show(null, Loc.T(toggle.Label), on ? Loc.T("On") : Loc.T("Off"));
        TrySave();
        return true;
    }

    /// <summary>Applies a profile by name (tray menu, shortcut, command line); false when there is none. The OSD (when on) says what it did.</summary>
    private bool ApplyProfile(string name)
    {
        if (VolumeProfile.Find(_settings.Profiles, name) is not { } profile) return false;
        var r = ProfileApplier.Apply(profile, _audio);
        var total = r.Applied + r.Missing;
        _osd.Show(null, Loc.F("Profile: {0}", profile.Name),
            total == 0 ? (r.MasterSet ? Loc.T("Master volume set") : Loc.T("Empty profile")) : r.Missing == 0 ? Loc.F("{0} app(s) set", r.Applied) : Loc.F("{0} of {1} apps set (others not playing)", r.Applied, total));
        return true;
    }

    /// <summary>
    /// Tray menu: the apps that play now become a new profile, at the level the user had (not the one ducking or leveling lowered
    /// them to). Refused while the settings window is open: its Save would drop the new profile.
    /// </summary>
    private void SaveCurrentAsProfile()
    {
        if (_settingsWindow is { IsLoaded: true })
        {
            _tray?.Notify("Sonic Screwdriver", Loc.T("The settings window is open: close it first."));
            return;
        }
        var apps = _audio.GetApps();
        if (apps.Count == 0)
        {
            _tray?.Notify("Sonic Screwdriver", Loc.T("Nothing is playing."));
            return;
        }
        var profile = VolumeProfile.Capture(_settings.Profiles, Loc.T("Saved volumes"), apps.Select(a => (a.ExeName, _ledger.Original(a.ExeName) ?? a.Volume)));
        _settings.Profiles.Add(profile);
        TrySave();
        _tray?.Notify("Sonic Screwdriver", Loc.F("Profile \"{0}\" saved.", profile.Name));
    }

    /// <summary>
    /// Registers every RegisterHotKey shortcut except the mode toggle (none while competitive mode is on: they are shortcuts).
    /// A chord that Windows or another program already owns is reported and skipped, never fatal.
    /// </summary>
    private void ApplyHotkeys()
    {
        var items = new List<(Hotkey, string)>();
        var bare = new Dictionary<int, string>();
        _freeMap = _settings.CompetitiveMode ? FreeHotkeyMap.Empty : FreeHotkeyMap.From(_settings.FreeHotkeys);
        for (var i = 0; i < _freeMap.Entries.Count; i++) items.Add((_freeMap.Entries[i].Hotkey, ActionIds.FreePrefix + i));
        if (!_settings.CompetitiveMode)
        {
            // A key alone goes to the keyboard hook (it passes the key on); a chord is registered with Windows.
            void AddNamed(string? text, string id)
            {
                if (!Hotkey.TryParse(text, out var chord, allowBare: true)) return;
                // Mouse buttons go through the registry (mouse hook): the keyboard hook never sees them.
                if (chord.Modifiers == Modifiers.None && !MouseHotkeyHook.IsMouseButton(chord.VirtualKey)) bare[chord.VirtualKey] = id;
                else items.Add((chord, id));
            }
            AddNamed(_settings.MuteAllHotkey, ActionIds.MuteAll);
            AddNamed(_settings.MicMuteHotkey, ActionIds.Mic);
            if (_settings.MicRelayEnabled == true) AddNamed(_settings.MicGateHotkey, ActionIds.MicGate);
            if (_settings.AppMicMuteEnabled) AddNamed(_settings.AppMicMuteHotkey, ActionIds.AppMic);
            foreach (var p in _settings.Profiles)
                if (Hotkey.TryParse(p.Hotkey, out var chord)) items.Add((chord, ActionIds.ProfilePrefix + p.Name));
            foreach (var (toggleId, toggleChord) in _settings.ToggleHotkeys) AddNamed(toggleChord, ActionIds.TogglePrefix + toggleId);
        }
        if (_hook is not null) _hook.BareKeys = bare;
        var failed = _hotkeys.Apply(items);
        if (failed.Count > 0)
            _tray?.Notify("Sonic Screwdriver", Loc.F("Shortcut {0} is already taken and was not registered.", string.Join(", ", failed)));
    }

    /// <summary>Switches competitive mode from the tray menu or the shortcut, and saves the choice.</summary>
    private void SetCompetitive(bool on, bool notify)
    {
        _autoMode.UserChanged(on); // a manual switch always wins over the automatic list
        if (on == _settings.CompetitiveMode) return;
        _settings.CompetitiveMode = on;
        ApplyMode();
        PollAutoPrograms(); // the program-start profiles are watched again after leaving the mode (and the timer follows)
        TrySave();
        if (notify)
            _tray?.Notify(on ? Loc.T("Competitive mode: on") : Loc.T("Competitive mode: off"),
                on ? Loc.T("Shortcuts, on-screen display and wheel are off.") : Loc.T("Shortcuts, on-screen display and wheel are back."));
    }

    /// <summary>
    /// Every 5 s while an enabled program is listed: one snapshot of the process names (no process is opened).
    /// Runs once more after the list changes, so that turning the last entry off also ends an automatic "on".
    /// </summary>
    private void PollAutoPrograms()
    {
        var autoAny = _settings.AutoPrograms.Any(p => p.Enabled);
        // Profiles that start with a program use the same snapshot; never while competitive mode is on (no lookups).
        var any = AutoPollPolicy.Wanted(_settings);
        var running = any ? ProcessNames.Running() : new HashSet<string>();
        var program = AutoCompetitive.FirstRunning(_settings.AutoPrograms, running);
        if (_autoMode.Evaluate(program is not null, _settings.CompetitiveMode) is { } on)
        {
            _settings.CompetitiveMode = on; // not saved: it follows the program, not a preference
            ApplyMode();
            _tray?.Notify(on ? Loc.T("Competitive mode: on") : Loc.T("Competitive mode: off"),
                on ? Loc.F("Turned on because {0} is running.", program) : Loc.T("The program has exited."));
        }
        if (_settings.CompetitiveMode || !ProfileTriggers.Any(_settings.Profiles)) _profileTriggers.Reset();
        else
            foreach (var profile in _profileTriggers.Started(_settings.Profiles, running))
            {
                // An app often opens its audio session a few seconds after it starts: apply again 10 s later.
                if (ApplyProfile(profile.Name)) { _retry.Add(profile); _profileRetry.Stop(); _profileRetry.Start(); }
            }
        _autoTimer.IsEnabled = AutoPollPolicy.Wanted(_settings);
    }

    private void RegisterModeHotkey()
    {
        Hotkey? hotkey = Hotkey.TryParse(_settings.CompetitiveHotkey, out var h) ? h : null;
        _tray!.ModeHotkeyText = hotkey?.ToString();
        if (_modeHotkey!.Apply(hotkey is { } h2 ? new[] { (h2, "mode") } : Array.Empty<(Hotkey, string)>()).Count > 0)
            _tray?.Notify("Sonic Screwdriver", Loc.F("The shortcut {0} for competitive mode is already taken.", hotkey));
    }

    private void InstallHook()
    {
        try
        {
            _hook!.Install();
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.F("Could not install the keyboard hook: {0}", ex.Message), "Sonic Screwdriver",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>Persists settings (plus an optional registry change); reports failures instead of hiding them.</summary>
    private void TrySave(Action? alsoDo = null)
    {
        foreach (var problem in SaveSteps.Run(() =>
        {
            // An automatic "on" follows a running program: it is never saved as the user's preference.
            var saved = _settings.CompetitiveMode;
            if (_autoMode.IsAutomatic) _settings.CompetitiveMode = false;
            try { _store.Save(_settings); }
            finally { _settings.CompetitiveMode = saved; }
        }, alsoDo))
            _tray?.Notify("Sonic Screwdriver", problem);
    }

    /// <summary>The flyout is created on first use and trims memory when hidden.</summary>
    private void ShowFlyout()
    {
        if (_flyout is null)
        {
            _flyout = new FlyoutWindow(_audio, () => _settings, () => { TrySave(); }, _media,
                () => _settings.MicrophoneInMixer && !_settings.CompetitiveMode && _mic is not null ? _micGuard.Wrap(_mic) : null)
            {
                ToggleMuteOthers = exe => ToggleMuteAll(exe),
                MuteAllActive = () => _muteAll.Active,
            };
            _flyout.IsVisibleChanged += (_, e) =>
            {
                if (e.NewValue is false)
                    Dispatcher.BeginInvoke(MemoryTrim.Trim, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            };
        }
        _flyout.ShowNearTray();
    }

    /// <summary>Runs on the hook thread: only posts the work to the UI thread.</summary>
    private void OnMediaAction(KeyBinding binding, MediaKey key) =>
        Dispatcher.BeginInvoke(async () =>
        {
            try { await _dispatcher.ExecuteAsync(binding, key); }
            catch (Exception ex) { ErrorLog.Default.Write("Shortcut action", ex); }
        });

    private void OpenSettings(AppSettings? imported = null)
    {
        if (_settingsWindow is { IsLoaded: true })
        {
            _settingsWindow.Activate();
            return;
        }
        // An import keeps what belongs to this installation; its mixer lists (hidden and pinned apps) are used by the first save.
        List<string>? importedHidden = null, importedPinned = null;
        if (imported is not null)
        {
            importedHidden = imported.HiddenApps;
            importedPinned = imported.PinnedApps;
            imported.CollapsedCards = _settings.CollapsedCards;
            imported.SkippedUpdateVersion = _settings.SkippedUpdateVersion;
        }
        _settingsWindow = new SettingsWindow(imported ?? _settings, _audio, _hotkeys.IsAvailable, _availableUpdate, imported is not null);
        _settingsWindow.OriginalVolume = _ledger.Original;
        _settingsWindow.SetupRequested += () =>
        {
            _settingsWindow!.Close();
            Dispatcher.BeginInvoke(() => RunSetup(firstRun: false));
        };
        _settingsWindow.ImportRequested += s =>
        {
            _settingsWindow!.Close();
            OpenSettings(s);
        };
        _settingsWindow.Saved += s =>
        {
            if (!_settingsWindow.CompetitiveModeEdited) s.CompetitiveMode = _settings.CompetitiveMode; // keep a toggle made while the window was open
            var modeChanged = s.CompetitiveMode != _settings.CompetitiveMode;
            if (_settingsWindow!.CompetitiveModeEdited) _autoMode.UserChanged(s.CompetitiveMode);
            s.PinnedApps = importedPinned ?? _settings.PinnedApps; // changed from the mixer, not from this window
            s.SkippedUpdateVersion = _settings.SkippedUpdateVersion; // set by the Skip button, saved at once
            s.HiddenApps = (importedHidden ?? _settings.HiddenApps).Except(_settingsWindow.ShownAgain, StringComparer.OrdinalIgnoreCase).ToList();
            importedHidden = importedPinned = null; // later saves follow the mixer again
            _settings = s;
            RebuildDecider();
            _dispatcher.CycleDeviceIds = s.CycleDeviceIds;
            _tray?.SetShortcuts(ShortcutLines(s));
            _osd.Configure(s.OsdEnabled, s.OsdSeconds);
            if (modeChanged) ApplyMode();
            else { ApplyHotkeys(); ApplyLimits(); ApplyRouting(); ApplyDevicePriority(); ApplyMicrophone(); ApplyMicGate(); ApplyDucking(); ApplyStreamer(); ApplyLeveling(); ApplyAppMic(); ApplyDeviceNotify(); }
            RegisterModeHotkey();
            PollAutoPrograms();
            TrySave(() => StartupRegistration.Set(s.StartWithWindows));
        };
        _settingsWindow.UpdateSkipped += version =>
        {
            _settings.SkippedUpdateVersion = version;
            _availableUpdate = null;
            if (_tray is not null) _tray.UpdateText = null;
            TrySave();
        };
        _settingsWindow.Closed += (_, _) =>
        {
            if (_settings.CollapsedCards is null || !_settings.CollapsedCards.SequenceEqual(_settingsWindow!.CollapsedCards)) { _settings.CollapsedCards = _settingsWindow!.CollapsedCards; TrySave(); } // folding a card is saved even without Save
            _settingsWindow = null;
            Dispatcher.BeginInvoke(MemoryTrim.Trim, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        };
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _autoTimer.Stop();
        _limitTimer.Stop();
        _quietTimer.Stop();
        _routeTimer.Stop();
        _priorityTimer.Stop();
        _profileRetry.Stop();
        _duckTimer.Stop();
        _streamTimer.Stop();
        _levelTimer.Stop();
        _appMicTimer.Stop();
        // Every lowered or muted app goes back to what the user had; one failure must not skip the others.
        ShutdownSteps.RunAll(() => _ducking?.Restore(), () => _streamer?.Restore(), () => _leveler?.Restore(), () => _muteAll?.Restore(), () => _appMic?.Unmute());
        _deviceNotifier.Dispose();
        _micMeter?.Dispose();
        _commandWindow?.Dispose();
        _mic?.Dispose();
        if (_micGate.Active)
        {
            RestoreRealMic();
            System.Media.SystemSounds.Exclamation.Play(); // the relay ends with the app: everyone else loses the cable
            Thread.Sleep(400);
        }
        RelayWatchdog.SignalCleanExit();
        _micGate.Dispose();
        _micGate2.Dispose();
        _hook?.Dispose();
        _modeHotkey?.Dispose();
        _hotkeys.Dispose();
        _tray?.Dispose();
        _audio?.Dispose();
        _showWait?.Unregister(null);
        _showEvent?.Dispose();
        if (_mutex is not null)
        {
            _mutex.ReleaseMutex();
            _mutex.Dispose();
        }
        base.OnExit(e);
    }
}
