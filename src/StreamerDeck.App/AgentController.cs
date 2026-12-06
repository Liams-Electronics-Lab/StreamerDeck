using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using StreamerDeck.App.Input;
using StreamerDeck.App.Overlay;
using StreamerDeck.Core;

namespace StreamerDeck.App;

public sealed record AgentOptions(bool TestInput, bool DryRun, bool NoStream, bool NoWatchdog, bool RealInput);

/// <summary>Wires controller input to the overlay and the actions, shows the home screen, and runs the wake flow and the home watchdog.</summary>
public sealed class AgentController : IDisposable
{
    readonly AgentOptions _opt;
    readonly AgentSettings _settings = AgentSettings.Load();
    readonly HostStore _hosts = new(HostStore.DefaultPath);
    readonly GestureEngine _gestures = new();
    readonly DispatcherTimer _clock, _watchdog, _toastTimer;
    // A long press (A or Enter held) opens the menu of a host tile or the dropdown of a bar button; a short press selects
    // when the button comes up.
    readonly DispatcherTimer _holdTimer, _deleteTimer;
    const int LongPressMs = 600;
    bool _selDown, _selPad, _selHeld, _aWas;
    long _mouseGone;
    // Process probes (WMI for the stream check) are slow; they run on a pool thread and the UI reads the cached result.
    readonly Timer _probe;
    volatile bool _streamingUp;
    DateTime _overlayInput = DateTime.Now;
    int _homeMissingSeconds;
    DateTime _lastChipRefresh = DateTime.MinValue;
    readonly StreamEndWatcher _endWatcher = new();
    bool? _fakeStreaming;
    // The text entry in progress: what to do with the text on Done.
    Action<string>? _onText;
    // What to do when the entry is cancelled; null drops it.
    Action? _onTextCancel;
    /// <summary>Runs with the picked colour as RRGGBB when Save is chosen in the colour picker.</summary>
    Action<string>? _onPick;
    /// <summary>The last reading had a D-pad direction down, so a Navigate event came from the D-pad and not from the stick.</summary>
    bool _dpadHeld;
    long _pickAt;
    CancellationTokenSource? _pairCts, _gamesCts, _findCts;
    // What the last auto find listed, in the order of the Found rows.
    List<FoundHost> _found = [];
    // The address being paired by the Add host flow. The host is stored only when pairing works. Null for a pairing from a host menu.
    string? _addHost;
    // Add host flow: the list was empty when it started (a new install), the name the host announced, and the host the end screen is for.
    bool _addFirst;
    string _addName = "", _addedHost = "";
    // The host menu was opened from Host management in Settings, so leaving it goes back there and not to the home page.
    bool _menuFromSettings;
    // The overlay is StreamerDeck's home (startup, wake, watchdog, or the home command): no idle timeout, and B at the top level does not close it.
    bool _atHome;
    // A stream was just started; the watchdog waits for it to connect (the host may have to wake first).
    DateTime _streamGraceUntil = DateTime.MinValue;
    const int StreamGraceSeconds = 90;
    const double ToastSeconds = 2.2;
    // Moonlight needs a moment to tear the stream down before a graceful end exits on its own.
    const int StreamLostWaitMs = 3000;
    // First run is installing Moonlight or the driver, and the installer may need the front.
    bool _installing;
    // The last try to take the focus back failed, so a repeat is not logged again.
    bool _frontRefused;

    public InputHub Input { get; }
    public OverlayModel Model { get; } = new();
    public OverlayWindow Overlay { get; }
    public MouseMode Mouse { get; } = new();
    /// <summary>The bar shown over a running stream (the tabbed frame is for when no stream runs).</summary>
    public StreamBarWindow Bar { get; }
    public BarModel BarModel { get; } = new();
    readonly DispatcherTimer _barNoteTimer;
    readonly HotKey? _hotKey;
    readonly MouseBadge _badge = new();
    string _schemeId = "winter";
    // Start up sequence: input is dropped while it runs.
    bool _intro, _introStream, _introOpenPlayed;
    Stopwatch? _introClock;
    readonly DispatcherTimer _introLimit;
    public string LastAction { get; private set; } = "";
    public int WakeFlows { get; private set; }
    public int HomeReopens { get; private set; }

    public AgentController(AgentOptions opt)
    {
        _opt = opt;
        SystemActions.DryRun = opt.DryRun;
        Input = new InputHub(opt.RealInput);
        Overlay = new OverlayWindow(Model);
        Bar = new StreamBarWindow(BarModel);
        _barNoteTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        _barNoteTimer.Tick += (_, _) => { _barNoteTimer.Stop(); BarModel.Note = ""; };
        Mouse.Changed += on =>
        {
            BarModel.Items[0].IsOn = on;
            if (on) _badge.ShowBadge(); else _badge.HideBadge();
        };

        Mouse.StreamKeyboardRequested += OpenBarKeyboard;
        Input.Reading += OnReading;
        Input.KindChanged += _ => ShowLegends();
        if (opt.RealInput)
        {
            _hotKey = new HotKey();
            _hotKey.Pressed += () => { Input.Used(InputKind.Keyboard); ToggleOverlay("Shift+Home"); };
        }
        Overlay.Command += HandleKey;
        Overlay.SelectPressed += () => KeySelectDown();
        Overlay.PickerUsed += () => _overlayInput = DateTime.Now;
        // Only the home screen hides its cursor, and only while nothing streams. The bar over a stream keeps it.
        Overlay.Pointer.HideWhenIdle = () => !_streamingUp;
        Overlay.PickerClicked += part => { Model.Picker.FocusOn(part); Handle(Cmd.Select); Overlay.Pointer.Show(); };
        Overlay.SelectReleased += () => SelectUp(pad: false);
        // Posted: the new foreground window is not final while the event runs.
        Overlay.Deactivated += (_, _) => Overlay.Dispatcher.BeginInvoke(() => GuardFrame(), DispatcherPriority.Background);
        Bar.Command += HandleKey;
        Bar.SelectPressed += () => KeySelectDown();
        Bar.SelectReleased += () => SelectUp(pad: false);
        _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clock.Tick += (_, _) => OnClock();
        _watchdog = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _watchdog.Tick += (_, _) => Watchdog();
        _holdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(LongPressMs) };
        _holdTimer.Tick += (_, _) => SelectHeld();
        _deleteTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _deleteTimer.Tick += (_, _) => { if (!Model.HostMenu.Tick()) _deleteTimer.Stop(); };
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(ToastSeconds) };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); Model.ToastVisible = false; };
        // Lifts the input block even if no frame is ever drawn.
        _introLimit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Intro.End + 3) };
        _introLimit.Tick += (_, _) => EndIntro();
        _probe = new Timer(_ => Probe(), null, Timeout.Infinite, Timeout.Infinite);
        ApplySettings();
        SystemEvents.PowerModeChanged += OnPowerMode;
        Health.AppRunning = true;
    }

    /// <summary>Pushes the current settings into the running pieces (gestures, keep-awake, client, texts).</summary>
    void ApplySettings()
    {
        _gestures.GuideEnabled = _settings.GuideOpensOverlay;
        _gestures.GuideHoldMs = _settings.GuideHoldMs;
        _gestures.ComboHoldMs = _settings.ComboHoldMs;
        BarModel.KeyScale = _settings.KeyboardSize / 100.0;
        BarModel.KeyOpacity = 1 - _settings.KeyboardTransparency / 100.0;
        BarModel.Keys.CloseOnEnter = _settings.KeyboardCloseOnEnter;
        BarModel.TaskManagerAvailable = !(_settings.Client == "moonlight" && _settings.CaptureKeys == "never");
        Input.KeepAwakeEnabled = _settings.KeepAwake;
        Sounds.Configure(_settings.UiSounds, _settings.Music, _settings.UiVolume);
        var schemeKey = _settings.ColourScheme == Scheme.CustomId
            ? string.Join(':', Scheme.CustomId, _settings.CustomMain, _settings.CustomGlow, _settings.CustomAccent, _settings.CustomCursor)
            : _settings.ColourScheme;
        if (_schemeId != schemeKey)
        {
            _schemeId = schemeKey;
            Scheme.Current = _settings.ColourScheme == Scheme.CustomId ? CustomScheme() : Scheme.Of(_settings.ColourScheme);
            Overlay.ApplyScheme();
            Bar.ApplyScheme();
            _badge.ApplyScheme();
        }
        ApplyPointer();
        Overlay.SetBackdrop(_settings.Background);
        Client.Settings = _settings.ToClient();
        ShowApplicableSettings();
        Model.HostChip.Label = Client.Settings.Host.Length > 0 ? Client.Settings.Host : "Host";
        Model.Subtitle = $"{Environment.MachineName}  ·  {Client.Name}";
    }

    Scheme CustomScheme()
    {
        Hsv.TryParseHex(_settings.CustomMain, out var main);
        Hsv.TryParseHex(_settings.CustomGlow, out var glow);
        Hsv.TryParseHex(_settings.CustomAccent, out var accent);
        Hsv.TryParseHex(_settings.CustomCursor, out var pointer);
        return Scheme.Custom(main, glow, accent, pointer);
    }

    /// <summary>Builds the mouse cursor in the scheme's colour and the chosen size and gives it to the frame and the bar. The connecting page takes it when it opens.</summary>
    void ApplyPointer()
    {
        if (_settings.CursorStyle == "system") CursorArt.UseSystem();
        else if (!CursorArt.Use(Scheme.Current.Pointer, _settings.CursorSize)) return;
        Overlay.Pointer.Set(CursorArt.Current);
        Bar.Pointer.Set(CursorArt.Current);
    }

    void ShowApplicableSettings() => Model.Settings.ShowApplicable(_settings.Client, _settings.ConsoleMode, _settings.GuideOpensOverlay,
        _settings.ColourScheme == Scheme.CustomId, _settings.CursorStyle == "system");

    void Probe()
    {
        try { _streamingUp = _fakeStreaming ?? Client.Streaming(); } catch { }
    }

    public void Start()
    {
        Probe();
        _probe.Change(1000, 1000);
        Input.Start();
        _clock.Start();
        _watchdog.Start();
        OnClock();
        ApplyAudio();
        Sounds.Start(device: !_opt.TestInput);
        // First run work follows the sequence, so a Windows prompt does not cover it.
        if (!_opt.TestInput) PlayIntro();
        Log.Info("agent", "started", ("version", typeof(AgentController).Assembly.GetName().Version), ("client", _settings.Client),
            ("console_mode", _settings.ConsoleMode), ("test_input", _opt.TestInput), ("dry_run", _opt.DryRun), ("no_stream", _opt.NoStream));
    }

    // ---------------- input ----------------

    void ShowLegends()
    {
        var devices = new InputDevices(Input.LastKind, Input.LastPadKind);
        Model.Legend.Devices = devices;
        BarModel.Legend.Devices = devices;
        _badge.SetPad(devices.Pad);
    }

    void OnReading(PadState s, long now)
    {
        // Moonlight starts every stream with its mouse mode off and drops it with the pad it was set on, so the record is
        // cleared once no stream runs or the controller is gone. A short gap does not count.
        if (_streamingUp && !(_opt.RealInput && s.Source == "none")) _mouseGone = 0;
        else if (_mouseGone == 0) _mouseGone = now;
        else if (now - _mouseGone >= MouseMode.GoneMs)
        {
            Mouse.Set(false);
            _badge.HidePrompt();
        }
        var events = _gestures.Update(s, now);
        _dpadHeld = s.Has(Pad.Up) || s.Has(Pad.Down) || s.Has(Pad.Left) || s.Has(Pad.Right);
        var a = s.Has(Pad.A);
        if (_aWas && !a) SelectUp(pad: true);
        _aWas = a;
        // The gestures above still see every reading, so a press made now is used up and not replayed later.
        if (_intro) return;
        if (_sp != null)
        {
            // The connecting screen has no menu; B gives up and goes back to the home screen.
            if (events.Any(e => e is Pressed { Button: Pad.B })) CancelSplash();
            return;
        }
        foreach (var e in events)
        {
            if (e is OpenOverlay o)
            {
                ToggleOverlay(o.Reason);
                return;
            }
        }
        if (Bar.IsOpen)
        {
            if (events.Count > 0) _overlayInput = DateTime.Now;
            foreach (var e in events) HandleBarEvent(e);
            Mouse.Update(s, now, false);
        }
        else if (Overlay.IsOpen)
        {
            if (events.Count > 0) _overlayInput = DateTime.Now;
            foreach (var e in events) HandleOverlay(e);
            PickerStick(s, now);
            Mouse.Update(s, now, false);
        }
        else Mouse.Update(s, now, _streamingUp, _settings.KeyboardQuickOpen);
    }

    /// <summary>The open gesture and the keyboard hotkey: closes the bar or the frame when one is up, otherwise opens one. Nothing during the connecting screen.</summary>
    public void ToggleOverlay(string reason)
    {
        if (_sp != null || _intro) return;
        if (Bar.IsOpen) CloseBar();
        else if (Overlay.IsOpen) CloseOverlay();
        else OpenOverlay(reason);
    }

    public void OpenOverlay(string reason, bool home = false)
    {
        // Over a running stream the gesture shows the bar; the frame is for when no stream runs.
        if (!home && _streamingUp) { OpenBar(reason); return; }
        Log.Info("overlay", "open", ("by", reason));
        _atHome = home;
        ShowHome();
        Model.ToastVisible = false;
        _toastTimer.Stop();
        _overlayInput = DateTime.Now;
        RefreshChips(force: true);
        OnClock();
        Overlay.Open();
        UpdateMusic();
        if (_settings.RumbleOnOpen && !home) Input.XInput?.Rumble();
    }

    public void CloseOverlay(bool restoreFocus = true)
    {
        _onText = null;
        _onTextCancel = null;
        _onPick = null;
        Model.Picker.Close();
        _atHome = false;
        _menuFromSettings = false;
        CancelSelect();
        _deleteTimer.Stop();
        EndPairing();
        CancelGames();
        CancelFind();
        foreach (var i in Model.PowerItems) i.IsArmed = false;
        Overlay.Dismiss(restoreFocus);
        EndIntro();
        UpdateMusic();
    }

    // ---------------- in-stream bar ----------------

    void OpenBar(string reason)
    {
        Log.Info("bar", "open", ("by", reason));
        CancelSelect();
        BarModel.Reset();
        BarModel.Items[0].IsOn = Mouse.Enabled;
        _overlayInput = DateTime.Now;
        Bar.Open();
        Sounds.Play(Snd.Open);
        if (_settings.RumbleOnOpen) Input.XInput?.Rumble();
    }

    /// <summary>Y and X held in mouse mode: the bar opens straight on its keyboard.</summary>
    void OpenBarKeyboard()
    {
        OpenBar("Y");
        BarModel.Index = BarModel.Items.ToList().FindIndex(i => i.Id == BarId.Keyboard);
        Act("host-keyboard");
        BarModel.KeyboardOpen = true;
    }

    public void CloseBar(bool restoreFocus = true)
    {
        if (!Bar.IsOpen) return;
        CancelSelect();
        _barNoteTimer.Stop();
        foreach (var i in BarModel.PowerItems) i.IsArmed = false;
        Bar.Dismiss(restoreFocus);
    }

    void HandleBarEvent(GestureEvent e)
    {
        if (e is Pressed { Button: Pad.A }) { SelectDown(pad: true); return; }
        // Y and X held show the keyboard from mouse mode, so on the keyboard Y hides it again and the stream gets the focus back.
        if (e is Pressed { Button: Pad.Y } && BarModel.KeyboardOpen) { CloseBar(); return; }
        if (Commands.From(e) is { } cmd) Handle(cmd);
        else if (e is Pressed { Button: Pad.Menu or Pad.Guide }) CloseBar();
    }

    void HandleBar(Cmd cmd)
    {
        var b = BarModel;
        // Moving away during a hold gives it up.
        if (cmd != Cmd.Select) CancelSelect();
        if (b.OptionsOpen) { HandleBarOptions(cmd); return; }
        if (b.MenuOpen)
        {
            switch (cmd)
            {
                case Cmd.Select:
                    if (b.HasOptions) OpenBarOptions();
                    else if (b.TaskManagerAvailable) OpenHostTaskManager();
                    break;
                case Cmd.Up or Cmd.Back: b.MenuOpen = false; break;
            }
            return;
        }
        if (b.KeyboardOpen)
        {
            switch (b.Keys.Handle(cmd))
            {
                case HostKeyResult.Sent:
                    // Close on Enter closes the whole bar once the key is typed, so the stream keeps the focus.
                    if (b.Keys.Stroke.Vk == EnterKey && _settings.KeyboardCloseOnEnter) _closeAfterTyping = true;
                    TypeOnHost(b.Keys.Stroke);
                    break;
                case HostKeyResult.Close: b.KeyboardOpen = false; break;
            }
            return;
        }
        if (b.PowerOpen)
        {
            switch (cmd)
            {
                case Cmd.Up: b.PowerIndex--; break;
                case Cmd.Down: b.PowerIndex++; break;
                case Cmd.Select: Activate(b.PowerSelected); break;
                case Cmd.Back: b.PowerOpen = false; break;
            }
            return;
        }
        switch (cmd)
        {
            case Cmd.Left: b.Move(-1); break;
            case Cmd.Right: b.Move(1); break;
            case Cmd.Select: ActivateBar(b.Selected.Id); break;
            case Cmd.Back: CloseBar(); break;
        }
    }

    const byte EnterKey = 0x0D;

    void OpenBarMenu()
    {
        Act("bar-menu " + BarModel.Selected.Id);
        _overlayInput = DateTime.Now;
        BarModel.Note = "";
        BarModel.MenuOpen = true;
    }

    void OpenBarOptions()
    {
        BarModel.OpenOptions();
        foreach (var row in BarModel.OptionRows) row.Show(_settings.Get(row.Key));
    }

    /// <summary>The options popup: left, right and A change the selected row, which is saved at once.</summary>
    void HandleBarOptions(Cmd cmd)
    {
        var b = BarModel;
        var changed = false;
        switch (cmd)
        {
            case Cmd.Up: b.MoveOption(-1); break;
            case Cmd.Down: b.MoveOption(1); break;
            case Cmd.Left: changed = b.SelectedOption.Step(-1); break;
            case Cmd.Right: changed = b.SelectedOption.Step(1); break;
            case Cmd.Select: changed = b.SelectedOption.Next(); break;
            case Cmd.Back: b.OptionsOpen = false; break;
        }
        if (!changed) return;
        _settings.Apply(b.SelectedOption.Key, b.SelectedOption.Value);
        _settings.Save();
        ApplySettings();
    }

    void ActivateBar(BarId id)
    {
        switch (id)
        {
            case BarId.Mouse:
                // Moonlight switches its mouse mode on a Start hold on the pad it reads, so the bar only says so; Mouse follows the hold.
                Act("mouse-prompt");
                CloseBar();
                _badge.ShowPrompt(Mouse.Enabled);
                break;
            case BarId.Keyboard:
                Act("host-keyboard");
                BarModel.KeyboardOpen = true;
                break;
            case BarId.Guide:
                if (!_opt.DryRun && !FirstRun.ViGemInstalled) { BarNote("Guide needs the ViGEmBus driver. Run StreamerDeck.exe first-run"); break; }
                Act("guide-to-host");
                CloseBar();
                _ = SendGuideAsync();
                break;
            case BarId.Stats:
                // Moonlight's own shortcut for its performance overlay, typed once the stream has the focus back.
                Act("stream-stats");
                CloseBar();
                _ = Task.Delay(250).ContinueWith(_ => SystemActions.SendChord(0x11, 0x12, 0x10, 0x53)); // Ctrl+Alt+Shift+S
                break;
            case BarId.Power:
                BarModel.PowerOpen = true;
                break;
        }
    }

    readonly VirtualPad _pad = new();
    public int GuideSent { get; private set; }

    /// <summary>Plug in, registered, press, forwarded: how long each step waits (ms). Moonlight needs a moment to see a new pad and to pass the release on.</summary>
    const int GuideSettleMs = 800, GuideReleaseMs = 500;
    bool _guideBusy;

    /// <summary>
    /// Sends a Guide press to the host through a virtual pad that exists only for that press, so the host is left with
    /// the real controllers only. The bar has held the focus so far and Moonlight forwards the pad only while it has it,
    /// so the bar closes first. A second request while one runs is ignored.
    /// </summary>
    async Task SendGuideAsync()
    {
        if (_guideBusy) return;
        _guideBusy = true;
        try
        {
            if (!_opt.DryRun)
            {
                await Task.Delay(250);
                await Task.Run(_pad.Connect);
                try
                {
                    await Task.Delay(GuideSettleMs);
                    await _pad.PressGuideAsync(100);
                    await Task.Delay(GuideReleaseMs);
                }
                finally { _pad.Disconnect(); }
            }
            GuideSent++;
            Log.Info("bar", "guide sent to the host");
        }
        catch (Exception ex)
        {
            Log.Error("bar", "guide to the host failed", ex);
            ShowToast("Guide to the host failed. Run StreamerDeck.exe status");
        }
        finally { _guideBusy = false; }
    }

    readonly Queue<KeyStroke> _typed = new();
    bool _typing, _closeAfterTyping;
    public int HostKeysSent { get; private set; }
    public int TaskManagerSent { get; private set; }

    /// <summary>
    /// Ctrl+Shift+Esc for the host, typed once the bar has closed and the stream has the focus (like the stats chord).
    /// Moonlight sends it to the host only when it captures system keyboard shortcuts; otherwise this PC opens its own
    /// Task Manager.
    /// </summary>
    void OpenHostTaskManager()
    {
        Act("host-task-manager");
        CloseBar();
        _ = SendTaskManagerAsync();
    }

    async Task SendTaskManagerAsync()
    {
        await Task.Delay(250);
        SystemActions.SendKey(0x1B, ctrl: true, shift: true);
        TaskManagerSent++;
        Log.Info("bar", "task manager keys sent to the host");
    }

    void TypeOnHost(KeyStroke k)
    {
        _typed.Enqueue(k);
        if (!_typing) _ = TypeQueuedAsync();
    }

    /// <summary>
    /// Moonlight forwards keys only while it has the focus, and the bar holds the focus so the stream stops getting the
    /// pad. So the stream gets the focus for a moment, the queued keys are typed in that one trip, and the bar takes it back.
    /// </summary>
    async Task TypeQueuedAsync()
    {
        _typing = true;
        try
        {
            var real = !_opt.DryRun;
            if (real)
            {
                if (!ForegroundWindow.Force(Bar.StreamWindow)) { _typed.Clear(); _closeAfterTyping = false; BarNote("Could not reach the stream window"); return; }
                await Task.Delay(60);
            }
            while (_typed.TryDequeue(out var k))
            {
                SystemActions.SendKey(k.Vk, k.Ctrl, k.Alt, k.Shift);
                HostKeysSent++;
                if (real) await Task.Delay(20);
            }
            if (_closeAfterTyping) CloseBar();
            else if (real && Bar.IsOpen) ForegroundWindow.Force(Bar.Handle);
        }
        finally { _typing = false; _closeAfterTyping = false; }
    }

    void BarNote(string text)
    {
        BarModel.Note = text;
        _barNoteTimer.Stop();
        _barNoteTimer.Start();
    }

    /// <summary>Runs a command on the host over SSH (sleep, shut down) and closes the bar. The stream ends by itself.</summary>
    void HostPower(StreamClients.Command? cmd, string what)
    {
        if (cmd == null) { BarModel.PowerOpen = false; BarNote("Select a host first"); return; }
        Act(what);
        CloseBar();
        if (!_settings.SshUsed && StreamClients.UsesSsh(cmd))
        {
            _settings.SshUsed = true;
            _settings.Save();
        }
        if (_opt.DryRun) { Log.Info("client", "dry-run: " + what, ("command", cmd)); return; }
        StreamClients.Start(cmd, what);
    }

    /// <summary>The left stick moves the cursor of the colour picker while it is up. Its directions are not navigation then.</summary>
    void PickerStick(PadState s, long now)
    {
        if (!Model.ShowPicker) { _pickAt = 0; return; }
        var dt = _pickAt == 0 ? 0 : Math.Min(0.1, (now - _pickAt) / 1000.0);
        _pickAt = now;
        if (Model.Picker.Stick(s.LX, s.LY, dt)) { _overlayInput = DateTime.Now; Overlay.Pointer.Away(); }
    }

    void HandleOverlay(GestureEvent e)
    {
        // Over the colour picker only the D-pad moves between its parts; the stick moves the cursor instead.
        if (e is Navigate && Model.ShowPicker && !_dpadHeld) return;
        if (e is Pressed { Button: Pad.A }) { SelectDown(pad: true); return; }
        if (Commands.From(e) is { } cmd) Handle(cmd);
        else if (e is Pressed { Button: Pad.Menu or Pad.Guide }) CloseOverlay();
    }

    /// <summary>A navigation key from the keyboard, as opposed to the same command from a controller.</summary>
    public void HandleKey(Cmd cmd)
    {
        Input.Used(InputKind.Keyboard);
        Handle(cmd);
    }

    public void KeySelectDown()
    {
        Input.Used(InputKind.Keyboard);
        SelectDown(pad: false);
    }

    /// <summary>The one entry for navigation, from the controller, the keyboard or the test pipe. Ignored while the overlay is closed.</summary>
    public void Handle(Cmd cmd)
    {
        var bar = Bar.IsOpen;
        if (_intro || !bar && !Overlay.IsOpen) return;
        // The keyboard and the controller both come through here: the mouse cursor steps aside.
        if (!bar) Overlay.Pointer.Away();
        var before = NavSig();
        var key = KeyboardSound(cmd);
        Dispatch(cmd);
        NavSound(cmd, bar, before, key);
    }

    void Dispatch(Cmd cmd)
    {
        if (Bar.IsOpen) { _overlayInput = DateTime.Now; HandleBar(cmd); return; }
        if (!Overlay.IsOpen) return;
        _overlayInput = DateTime.Now;
        if (Model.ShowPicker) { HandlePicker(cmd); return; }
        if (Model.CrumbsFocused) { HandleCrumbs(cmd); return; }
        if (Model.TabsFocused && Model.ShowTabs) { HandleTabs(cmd); return; }
        switch (Model.Page)
        {
            case "pair": HandlePair(cmd); break;
            case "added": HandleAdded(cmd); break;
            case "apps": HandleApps(cmd); break;
            case "hostmenu": HandleHostMenu(cmd); break;
            case "keyboard": HandleKeyboard(cmd); break;
            case "power": HandlePower(cmd); break;
            case "health": HandleHealth(cmd); break;
            case "about": HandleAbout(cmd); break;
            case "settings" or "area": HandleSettings(cmd); break;
            case "home": HandleHome(cmd); break;
        }
    }

    // ---------------- sounds ----------------

    /// <summary>Where the focus is, as one string: a command that leaves it unchanged did not move anything.</summary>
    string NavSig()
    {
        if (Bar.IsOpen)
        {
            var b = BarModel;
            return string.Join('|', true, b.Index, b.MenuOpen, b.OptionsOpen, b.KeyboardOpen, b.PowerOpen, b.PowerIndex, b.Keys.Selected.Plain);
        }
        if (!Overlay.IsOpen) return "";
        var m = Model;
        return string.Join('|', m.Page, m.Depth, m.TabsFocused, m.TabIndex, m.CrumbsFocused, m.CrumbIndex, m.Home.Index, m.Games.Index,
            m.Settings.Index, m.Settings.Selected.Value, m.PowerIndex, m.HostMenu.Index, m.HostMenu.Mode, m.Osk.Selected.Plain,
            m.IsAbout ? Overlay.AboutOffset : 0, m.Picker.IsOpen, m.Picker.Focus, m.Picker.Hex);
    }

    /// <summary>
    /// The sound of a key press on one of the on screen keyboards, chosen before the key is handled. Backspace, Enter, Ctrl,
    /// Shift and Caps end the highlight sound, the other keys play it. Null anywhere else, and for a move.
    /// </summary>
    Snd? KeyboardSound(Cmd cmd)
    {
        if (cmd is not (Cmd.Select or Cmd.Back)) return null;
        if (Bar.IsOpen)
        {
            var b = BarModel;
            if (cmd == Cmd.Back || !b.KeyboardOpen || b.OptionsOpen || b.MenuOpen) return null;
            return HostKeySound(b.Keys.Selected.Kind, b.Keys.Selected.Vk);
        }
        if (!Overlay.IsOpen || !Model.IsKeyboard) return null;
        if (cmd == Cmd.Back) return Model.Osk.Text.Length == 0 ? Snd.Back : Snd.HighlightEnd;
        return OskKeySound(Model.Osk.Selected.Kind);
    }

    internal static Snd HostKeySound(HostKind kind, byte vk) => kind switch
    {
        HostKind.Close => Snd.Back,
        HostKind.Shift or HostKind.Ctrl or HostKind.Caps => Snd.HighlightEnd,
        _ => vk is 0x0D or 0x08 ? Snd.HighlightEnd : Snd.Highlight,
    };

    internal static Snd OskKeySound(OskKind kind) => kind switch
    {
        OskKind.Char or OskKind.Space => Snd.Highlight,
        OskKind.Cancel => Snd.Back,
        _ => Snd.HighlightEnd,
    };

    /// <summary>
    /// One sound per command in the frame: a move plays the highlight sound, or the end sound with a shake when it ran into the
    /// end of a list; A plays enter; B plays back when it went somewhere. The bar is silent for moves.
    /// </summary>
    void NavSound(Cmd cmd, bool bar, string before, Snd? key)
    {
        if (key is { } k) { Sounds.Play(k); return; }
        var changed = NavSig() != before;
        switch (cmd)
        {
            case Cmd.Select: Sounds.Play(Snd.Enter); break;
            case Cmd.Back:
                if (changed) Sounds.Play(Snd.Back);
                break;
            default:
                if (bar) break;
                if (changed) Sounds.Play(Snd.Highlight);
                else if (AtEnd(cmd)) { Sounds.Play(Snd.HighlightEnd); Overlay.Shake(); }
                break;
        }
    }

    /// <summary>The move was stopped by the end of a list that does not wrap. Moves that only wrap or that have nothing to move over are not ends.</summary>
    bool AtEnd(Cmd cmd)
    {
        if (!Overlay.IsOpen) return false;
        var m = Model;
        if (m.ShowPicker) return m.Picker.AtEnd(cmd);
        var side = cmd is Cmd.Left or Cmd.Right;
        if (m.CrumbsFocused) return side;
        if (m.TabsFocused && m.ShowTabs) return side && m.TabIndex != OverlayModel.PowerTab;
        return m.Page switch
        {
            "home" => side && m.Home.Selected != null,
            "apps" => m.Games.Selected != null,
            "power" => !side,
            "about" => cmd == Cmd.Down,
            "settings" or "area" => side && m.Settings.Selected.ShowArrows,
            _ => false,
        };
    }

    /// <summary>The music plays while the frame is up and nothing streams or connects.</summary>
    void UpdateMusic(double? fade = null)
    {
        var on = !_intro && Overlay.IsOpen && !_streamingUp && _sp == null;
        if (fade is { } seconds) Sounds.Music(on, seconds);
        else Sounds.Music(on);
    }

    /// <summary>
    /// B and Escape on a top level page: Settings goes to Home, and Home (or Settings) closes the overlay when it was opened
    /// with the gesture. The home screen itself stays.
    /// </summary>
    void GoUp()
    {
        if (Model.IsSettings && _atHome) ShowHome();
        else if (!_atHome) CloseOverlay();
    }

    /// <summary>Goes up one screen and stops what it was doing (a pairing, an app list).</summary>
    void Leave()
    {
        switch (Model.Page)
        {
            case "pair": EndPairing(); break;
            case "apps": CancelGames(); break;
            case "hostmenu" when Model.HostMenu.Mode == HostMenuMode.AddFind:
                CancelFind();
                Model.HostMenu.ShowAddChoice();
                break;
            case "area": Model.Settings.Show("", "area-" + Model.Settings.Area); break;
        }
        Model.Pop();
    }

    /// <summary>The breadcrumb: left and right move along it, A on an earlier crumb goes back to that screen, Down or B returns to the screen.</summary>
    void HandleCrumbs(Cmd cmd)
    {
        var m = Model;
        switch (cmd)
        {
            case Cmd.Left: m.MoveCrumb(-1); break;
            case Cmd.Right: m.MoveCrumb(1); break;
            case Cmd.Select:
                var depth = m.CrumbIndex + 1;
                if (depth == m.Depth) { m.FocusContent(); break; }
                while (m.Depth > depth) Leave();
                break;
            case Cmd.Down or Cmd.Back: m.FocusContent(); break;
        }
    }

    void HandleHealth(Cmd cmd)
    {
        switch (cmd)
        {
            case Cmd.Up: Model.FocusCrumbs(); break;
            case Cmd.Back: Leave(); break;
        }
    }

    /// <summary>Up and down scroll the page; up from the top goes to the breadcrumb like on the other screens.</summary>
    void HandleAbout(Cmd cmd)
    {
        switch (cmd)
        {
            case Cmd.Down: Overlay.ScrollAbout(1); break;
            case Cmd.Up:
                if (!Overlay.ScrollAbout(-1)) Model.FocusCrumbs();
                break;
            case Cmd.Back: Leave(); break;
        }
    }

    /// <summary>The tab row and the power button above it: left and right switch between Settings and Home, up reaches power, A on it opens its page.</summary>
    void HandleTabs(Cmd cmd)
    {
        var m = Model;
        switch (cmd)
        {
            case Cmd.Left or Cmd.Right when m.TabIndex != OverlayModel.PowerTab:
                var to = cmd == Cmd.Left ? OverlayModel.SettingsTab : OverlayModel.HomeTab;
                if (to == OverlayModel.HomeTab && !m.IsHome) ShowHome();
                else if (to == OverlayModel.SettingsTab && !m.IsSettings) OpenSettings();
                m.FocusTabs(to);
                break;
            case Cmd.Up:
                m.FocusTabs(OverlayModel.PowerTab);
                break;
            case Cmd.Down when m.TabIndex == OverlayModel.PowerTab:
                m.FocusTabs();
                break;
            case Cmd.Down or Cmd.Back:
                m.FocusContent();
                break;
            case Cmd.Select:
                if (m.TabIndex == OverlayModel.PowerTab) OpenPower(); else m.FocusContent();
                break;
        }
    }

    void OpenPower()
    {
        Model.PowerIndex = 0;
        Model.Push("power");
    }

    void HandlePower(Cmd cmd)
    {
        switch (cmd)
        {
            case Cmd.Up: Model.PowerIndex--; break;
            case Cmd.Down: Model.PowerIndex++; break;
            case Cmd.Select: Activate(Model.PowerSelected); break;
            case Cmd.Back:
                Model.Pop();
                Model.FocusTabs(OverlayModel.PowerTab);
                break;
        }
    }

    /// <summary>
    /// Opens the on screen keyboard on <paramref name="text"/>. Done passes the text to <paramref name="onDone"/>; Cancel runs
    /// <paramref name="onCancel"/> when given. Closing the overlay drops the entry without either.
    /// </summary>
    public void EditText(string title, string text, int maxLength, Action<string> onDone, Action? onCancel = null)
    {
        _onText = onDone;
        _onTextCancel = onCancel;
        Model.Osk.Open(title, text, maxLength);
        Model.Push("keyboard");
    }

    void HandleKeyboard(Cmd cmd)
    {
        var res = Model.Osk.Handle(cmd);
        if (res == OskResult.None) return;
        var done = res == OskResult.Done ? _onText : null;
        var cancel = res == OskResult.Cancel ? _onTextCancel : null;
        var text = Model.Osk.Text;
        _onText = null;
        _onTextCancel = null;
        Model.Pop();
        done?.Invoke(text);
        cancel?.Invoke();
    }

    // ---------------- colour picker ----------------

    /// <summary>Opens the colour picker on one of the three Custom colours. Save stores it and applies the scheme at once.</summary>
    void OpenPicker(string key)
    {
        var (title, current) = key switch
        {
            "custom-main" => ("Main colour", _settings.CustomMain),
            "custom-glow" => ("Second glow", _settings.CustomGlow),
            "custom-cursor" => ("Mouse cursor", _settings.CustomCursor),
            _ => ("Accent", _settings.CustomAccent),
        };
        Act("pick " + key);
        _pickAt = 0;
        _onPick = hex =>
        {
            switch (key)
            {
                case "custom-main": _settings.CustomMain = hex; break;
                case "custom-glow": _settings.CustomGlow = hex; break;
                case "custom-cursor": _settings.CustomCursor = hex; break;
                default: _settings.CustomAccent = hex; break;
            }
            _settings.Save();
            ApplySettings();
            ShowToast($"{title}: #{hex}");
        };
        Hsv.TryParseHex(current, out var c);
        Model.Picker.Open(title, c);
    }

    void HandlePicker(Cmd cmd)
    {
        var p = Model.Picker;
        switch (p.Handle(cmd))
        {
            case PickResult.Edit:
                EditText("Hex colour", p.HexDigits, 6, text => p.SetHex(text));
                break;
            case PickResult.Save:
                var done = _onPick;
                _onPick = null;
                p.Close();
                done?.Invoke(p.HexDigits);
                break;
            case PickResult.Cancel:
                _onPick = null;
                p.Close();
                break;
        }
    }

    void Act(string what) { LastAction = what; Log.Info("action", what); }

    void Activate(MenuItem item)
    {
        if (item.Confirm && !item.IsArmed)
        {
            item.IsArmed = true;
            Log.Info("overlay", "armed", ("item", item.Id));
            return;
        }
        switch (item.Id)
        {
            case ItemId.ExitApp:
                Act("exit-app");
                CloseOverlay(restoreFocus: false);
                ExitApp();
                break;
            case ItemId.ExitStream:
                Act("exit-stream");
                CloseBar(restoreFocus: false);
                Client.StopStream();
                OpenHome("exit-stream");
                break;
            case ItemId.ShutdownHost:
                HostPower(StreamClients.HostShutdown(Client.Settings), "shut down the host");
                break;
            case ItemId.SleepHost:
                HostPower(StreamClients.HostSleep(Client.Settings), "put the host to sleep");
                break;
            case ItemId.ShutdownPc:
                Act("shutdown-pc");
                CloseOverlay(restoreFocus: false);
                ShutdownPc();
                break;
        }
    }

    /// <summary>Ends the stream (and the host's app when that setting is on), shuts this PC down and closes StreamerDeck.</summary>
    void ShutdownPc()
    {
        if (_opt.DryRun) { Log.Info("action", "dry-run: shut down this PC"); return; }
        if (_streamingUp)
        {
            Client.StopStream();
            if (_settings.ExitAppOnDisconnect) StreamEndWatcher.Run(["exit-app"], Client.Settings, dryRun: false);
        }
        SystemActions.ShutdownThisPc();
        Application.Current.Shutdown();
    }

    /// <summary>Ends the stream (and the host's app when that setting is on), then closes StreamerDeck. Does not put the host to sleep.</summary>
    void ExitApp()
    {
        if (_opt.DryRun) { Log.Info("action", "dry-run: exit app"); return; }
        if (_streamingUp)
        {
            Client.StopStream();
            if (_settings.ExitAppOnDisconnect) StreamEndWatcher.Run(["exit-app"], Client.Settings, dryRun: false);
        }
        Application.Current.Shutdown();
    }

    public void ShowToast(string text, double seconds = ToastSeconds)
    {
        Model.Toast = text;
        Model.ToastVisible = true;
        _toastTimer.Stop();
        _toastTimer.Interval = TimeSpan.FromSeconds(seconds);
        _toastTimer.Start();
    }

    public async Task LoadHealthAsync()
    {
        Model.HealthBusy = true;
        Model.HealthSummary = "checking…";
        Model.HealthRows.Clear();
        try
        {
            var r = await Task.Run(() => Health.CollectAsync());
            Model.HealthRows.Clear();
            foreach (var row in r.Rows) Model.HealthRows.Add(row);
            var bad = r.Rows.Count(x => x.Level is Level.Bad or Level.Warn);
            Model.HealthSummary = bad == 0 ? "all green" : $"{bad} to check";
        }
        catch (Exception ex) { Model.HealthSummary = "failed: " + ex.Message; }
        finally { Model.HealthBusy = false; }
    }

    // ---------------- status chips, clock ----------------

    void OnClock()
    {
        Model.Clock = DateTime.Now.ToString("h:mm");
        Model.Date = DateTime.Now.ToString("dddd, MMMM d");
        if (Bar.IsOpen && _settings.OverlayTimeoutSeconds > 0 && DateTime.Now - _overlayInput > TimeSpan.FromSeconds(_settings.OverlayTimeoutSeconds))
        {
            Log.Info("bar", "closed after no input", ("seconds", _settings.OverlayTimeoutSeconds));
            CloseBar();
        }
        if (Overlay.IsOpen)
        {
            RefreshChips(force: false);
            var timeout = _settings.OverlayTimeoutSeconds;
            var pairing = Model.IsPair && Model.Pair.Busy;
            if (timeout > 0 && !pairing && !_atHome && DateTime.Now - _overlayInput > TimeSpan.FromSeconds(timeout)) { Log.Info("overlay", "closed after no input", ("seconds", timeout)); CloseOverlay(); }
        }
    }

    void RefreshChips(bool force)
    {
        Model.PadChip.Text = Input.ActiveSource == "none" ? "none" : Input.ActiveSource;
        Model.PadChip.Level = Input.ActiveSource == "none" ? Level.Warn : Level.Ok;
        if (!force && DateTime.Now - _lastChipRefresh < TimeSpan.FromSeconds(10)) return;
        _lastChipRefresh = DateTime.Now;
        _ = Task.Run(async () =>
        {
            var host = await Client.ReachableAsync(TimeSpan.FromSeconds(6));
            Application.Current.Dispatcher.Invoke(() =>
            {
                Model.HostChip.Text = host switch { 0 => "online", -2 => "unknown", _ => "offline" };
                Model.HostChip.Level = host == 0 ? Level.Ok : Level.Info;
            });
        });
    }

    // ---------------- home, stream, wake ----------------

    /// <summary>Opens StreamerDeck's home screen: the hosts, then the apps of the chosen host.</summary>
    public void OpenHome(string reason)
    {
        Log.Info("home", "open", ("by", reason));
        if (!Overlay.IsOpen) { OpenOverlay(reason, home: true); return; }
        _atHome = true;
        ShowHome();
    }

    /// <summary>The start up behavior (setting): show the home screen, or start the configured stream.</summary>
    public void RunStartup()
    {
        Log.Info("startup", "start", ("mode", _settings.Startup));
        if (_settings.Startup == "stream" && StreamClients.Launch(Client.Settings) != null && !StreamSuppressed("startup") && StartStream()) return;
        OpenHome("startup");
    }

    // ---------------- start up sequence ----------------

    /// <summary>
    /// The first open of a run: the animation, the fade to the UI background, then the UI. With the start up setting on
    /// Start stream the stream starts after the animation and the UI is not revealed.
    /// </summary>
    public async void PlayIntro()
    {
        if (_intro) return;
        Log.Info("startup", "intro", ("mode", _settings.Startup));
        CancelSelect();
        _intro = true;
        _introClock = null;
        _introOpenPlayed = false;
        _introStream = _settings.Startup == "stream" && StreamClients.Launch(Client.Settings) != null;
        Overlay.PoseIntro(0);
        OpenHome("startup");
        UpdateMusic();
        _introLimit.Start();
        await Task.WhenAny(Sounds.Ready, Task.Delay(1500));
        if (!_intro || _introClock != null) return;
        Sounds.Play(Snd.Startup);
        _introClock = Stopwatch.StartNew();
        CompositionTarget.Rendering += OnIntroFrame;
    }

    void OnIntroFrame(object? sender, EventArgs e)
    {
        if (!_intro || _introClock == null) return;
        var t = _introClock.Elapsed.TotalSeconds * Intro.Speed;
        if (_introStream && t >= Intro.SplashEnd)
        {
            // Tried once: when the stream does not start, the home screen is revealed as usual.
            _introStream = false;
            if (!StreamSuppressed("startup") && StartStream())
            {
                CloseOverlay(restoreFocus: false);
                return;
            }
        }
        if (!_introOpenPlayed && t >= Intro.RevealStart)
        {
            _introOpenPlayed = true;
            Sounds.Play(Snd.Open);
        }
        if (t >= Intro.End) EndIntro();
        else Overlay.PoseIntro(t);
    }

    void EndIntro()
    {
        if (!_intro) return;
        _intro = false;
        _introLimit.Stop();
        CompositionTarget.Rendering -= OnIntroFrame;
        Overlay.ClearIntro();
        _overlayInput = DateTime.Now;
        UpdateMusic(Intro.MusicFade);
        Log.Info("startup", "intro done", ("seconds", Math.Round(_introClock?.Elapsed.TotalSeconds ?? 0, 1)));
        if (!_opt.TestInput) RunFirstRun();
    }

    /// <summary>The hosts the client knows plus the ones added here; the selected host is always in the list.</summary>
    List<HostEntry> HostList()
    {
        var hosts = _hosts.Entries(StreamClients.KnownHostEntries(_settings.Client));
        if (_settings.Host.Length > 0 && !hosts.Any(h => h.Is(_settings.Host))) hosts.Insert(0, new HostEntry(_settings.Host));
        return hosts;
    }

    /// <summary>Puts the home page up as the only screen, with the selection on <paramref name="focus"/> or else the current host.</summary>
    void ShowHome(string? focus = null)
    {
        CancelGames();
        Model.Games.Clear();
        Model.Home.Show(HostList(), focus ?? _settings.Host);
        Model.Page = "home";
    }

    void HandleHome(Cmd cmd)
    {
        var home = Model.Home;
        switch (cmd)
        {
            case Cmd.Left or Cmd.Right:
                home.Move(cmd.AsNav()!.Value);
                break;
            case Cmd.Up:
                Model.FocusTabs();
                break;
            case Cmd.Select when home.IsAddTile:
                OpenAddHost();
                break;
            case Cmd.Select when home.Selected is { } tile:
                ChooseHost(tile.Key, tile.Name);
                break;
            case Cmd.Back:
                GoUp();
                break;
        }
    }

    /// <summary>Makes the host the one streamed from and returns the name the setting holds.</summary>
    string SelectHost(string host)
    {
        // A tile is found by its machine name; the setting may hold the address of the same machine, and then it stays as it is.
        if (HostList().Any(h => h.Name.Equals(host, StringComparison.OrdinalIgnoreCase) && h.Is(_settings.Host))) host = _settings.Host;
        if (!string.Equals(host, _settings.Host, StringComparison.OrdinalIgnoreCase))
        {
            _settings.Apply("host", host);
            _settings.Save();
            ApplySettings();
        }
        return host;
    }

    /// <summary>Selects the host. Moonlight lists its apps on a screen of their own; the other clients have no list, so they start the stream.</summary>
    void ChooseHost(string host, string title)
    {
        host = SelectHost(host);
        Act("home-host " + host);
        if (_settings.Client != "moonlight") { StartFromHome(); return; }
        CancelGames();
        Model.Games.Start(host);
        Model.Push("apps", title);
        _gamesCts = new();
        _ = LoadGamesAsync(_gamesCts.Token);
    }

    /// <summary>The apps of the chosen host: the top edge of the grid leads up to the breadcrumb, A starts the stream.</summary>
    void HandleApps(Cmd cmd)
    {
        switch (cmd)
        {
            case Cmd.Up or Cmd.Down or Cmd.Left or Cmd.Right:
                if (!Model.Games.Move(cmd.AsNav()!.Value) && cmd == Cmd.Up) Model.FocusCrumbs();
                break;
            case Cmd.Select when Model.Games.Selected is { } tile:
                StartFromHome(tile.Name);
                break;
            case Cmd.Back:
                Leave();
                break;
        }
    }

    // ---------------- long press, host tile menu ----------------

    /// <summary>The host row has the focus, with no tab bar, breadcrumb or other screen in the way.</summary>
    bool HostTileFocused => Overlay.IsOpen && Model.IsHome && !Model.TabsFocused && !Model.CrumbsFocused && Model.Home.Selected != null && !Model.Home.IsAddTile;

    /// <summary>A bar button with a dropdown has the focus, with nothing open over the bar.</summary>
    bool BarButtonFocused => Bar.IsOpen && BarModel.HasMenu && !BarModel.MenuOpen && !BarModel.OptionsOpen && !BarModel.KeyboardOpen && !BarModel.PowerOpen;

    bool HoldTarget => BarButtonFocused || !Bar.IsOpen && HostTileFocused;

    /// <summary>
    /// A or Enter went down. On a host tile or a bar button with a dropdown it waits: held for 0.6 s it opens the menu,
    /// released sooner it selects. Anywhere else it selects at once.
    /// </summary>
    public void SelectDown(bool pad)
    {
        if (_intro) return;
        if (!HoldTarget) { Handle(Cmd.Select); return; }
        _selDown = true;
        _selPad = pad;
        _selHeld = false;
        _holdTimer.Stop();
        _holdTimer.Start();
    }

    void SelectHeld()
    {
        _holdTimer.Stop();
        if (!_selDown || !HoldTarget) return;
        _selHeld = true;
        if (_selPad) Input.XInput?.Rumble();
        Sounds.Play(Snd.Enter);
        if (Bar.IsOpen) OpenBarMenu();
        else OpenHostMenu();
    }

    /// <summary>A or Enter came up. Only the button that went down counts.</summary>
    public void SelectUp(bool pad)
    {
        if (!_selDown || _selPad != pad) return;
        _holdTimer.Stop();
        var held = _selHeld;
        _selDown = _selHeld = false;
        if (!held && HoldTarget) Handle(Cmd.Select);
    }

    void CancelSelect()
    {
        _holdTimer.Stop();
        _selDown = _selHeld = false;
    }

    void OpenHostMenu() => OpenHostMenu(FindHost(Model.Home.Selected!.Key), fromSettings: false);

    HostEntry FindHost(string name) => HostList().FirstOrDefault(h => h.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? new HostEntry(name);

    void OpenHostMenu(HostEntry entry, bool fromSettings)
    {
        _menuFromSettings = fromSettings;
        Act("host-menu " + entry.Name);
        Model.HostMenu.Open(entry, canPair: _settings.Client == "moonlight");
        Model.Push("hostmenu");
    }

    /// <summary>Leaves the host menu for the screen it was opened from.</summary>
    void CloseHostMenu()
    {
        _deleteTimer.Stop();
        LeaveHostMenu(Model.HostMenu.Host.Name);
    }

    /// <summary>
    /// Goes back to Host management, or to the home page, which is drawn again so a new name or a deleted host shows. The host
    /// rows are listed again either way. <paramref name="focus"/> is the machine name to select.
    /// </summary>
    void LeaveHostMenu(string? focus)
    {
        if (_menuFromSettings)
        {
            _menuFromSettings = false;
            Model.Pop();
            RefreshHostRows(focus);
        }
        else ShowHome(focus);
    }

    /// <summary>The choice of Auto find or Manual, on a titled screen over the home page or Host management.</summary>
    void OpenAddHost()
    {
        Act("add-host-choice");
        Model.HostMenu.ShowAddChoice();
        Model.Push("hostmenu", "Add host");
    }

    void HandleHostMenu(Cmd cmd)
    {
        var m = Model.HostMenu;
        switch (cmd)
        {
            case Cmd.Up:
                if (m.IsAdd && m.Index == 0) Model.FocusCrumbs();
                else m.Move(-1);
                break;
            case Cmd.Down: m.Move(1); break;
            case Cmd.Select: ActivateHostMenu(m.Selected.Id); break;
            case Cmd.Back:
                if (m.IsAdd) { Leave(); break; }
                if (m.Mode == HostMenuMode.Menu) { CloseHostMenu(); break; }
                _deleteTimer.Stop();
                m.ShowMenu();
                break;
        }
    }

    /// <summary>The address is StreamerDeck's to change only for a host added here; the client keeps the address of its own hosts.</summary>
    bool AddressEditable(HostEntry e) => !StreamClients.KnownHostEntries(_settings.Client).Any(k => k.Is(e.Name));

    void ActivateHostMenu(ItemId id)
    {
        var m = Model.HostMenu;
        var e = m.Host;
        switch (id)
        {
            case ItemId.HostConnect:
                _menuFromSettings = false;
                CloseHostMenu();
                ChooseHost(e.Name, e.Title);
                break;
            case ItemId.HostPair:
                CloseHostMenu();
                StartPairing(e.Name);
                break;
            case ItemId.AddAuto:
                Act("add-host-find");
                Model.Push("hostmenu", "Auto find");
                RunFind();
                break;
            case ItemId.AddRescan:
                RunFind();
                break;
            case ItemId.AddFound:
                if (m.Index < _found.Count)
                {
                    var hit = _found[m.Index];
                    BeginAdd(hit.Port == Mdns.DefaultPort ? hit.Address : $"{hit.Address}:{hit.Port}", hit.Name);
                }
                break;
            case ItemId.AddManual:
                EditText("Host address", "", 253, AddManual);
                break;
            case ItemId.HostEdit:
                m.ShowEdit(AddressEditable(e));
                break;
            case ItemId.HostName:
                EditText("Host name", e.Alias, 40, name => Rename(e, name));
                break;
            case ItemId.HostAddress:
                if (!AddressEditable(e)) { ShowToast($"{Client.Name} keeps this address"); break; }
                EditText("Host address", e.Name, 253, text => ChangeAddress(e, text));
                break;
            case ItemId.HostDelete:
                m.ShowDelete();
                _deleteTimer.Stop();
                _deleteTimer.Start();
                break;
            case ItemId.HostCancel:
                _deleteTimer.Stop();
                m.ShowMenu();
                break;
            case ItemId.HostDeleteNow:
                if (!m.DeleteReady) break;
                _deleteTimer.Stop();
                _ = DeleteHostAsync(e);
                break;
        }
    }

    /// <summary>Sets or clears the friendly name and stays on the edit rows.</summary>
    void Rename(HostEntry e, string text)
    {
        _hosts.SetAlias(e, text);
        Act("rename-host " + e.Name);
        var now = HostList().FirstOrDefault(h => h.Name.Equals(e.Name, StringComparison.OrdinalIgnoreCase)) ?? e;
        ShowToast(now.Alias.Length > 0 ? $"Renamed to {now.Alias}" : "Name cleared");
        RefreshHostRows();
        Model.HostMenu.Update(now);
        Model.HostMenu.ShowEdit(AddressEditable(now), 0);
    }

    void ChangeAddress(HostEntry e, string text)
    {
        if (_hosts.SetAddress(e, text) is not { } addr) { ShowToast("Not a valid address, or already in the list"); return; }
        Act($"host-address {e.Name} {addr}");
        if (e.Is(_settings.Host))
        {
            _settings.Apply("host", addr);
            _settings.Save();
            ApplySettings();
        }
        RefreshClientOptions();
        var now = HostList().FirstOrDefault(h => h.Name.Equals(addr, StringComparison.OrdinalIgnoreCase)) ?? new HostEntry(addr);
        Model.HostMenu.Update(now);
        Model.HostMenu.ShowEdit(AddressEditable(now), 1);
    }

    /// <summary>
    /// Removes the host from StreamerDeck and, for Moonlight, Moonlight's own record of it (which needs Moonlight closed, so it is
    /// closed first). A running stream blocks the delete. Under --dry-run Moonlight is not touched.
    /// </summary>
    async Task DeleteHostAsync(HostEntry e)
    {
        if (_streamingUp) { ShowToast("Stop the stream first"); Model.HostMenu.ShowMenu(); return; }
        Act("delete-host " + e.Name);
        if (_settings.Client == "moonlight")
        {
            if (_opt.DryRun) Log.Info("action", "dry-run: delete the moonlight record", ("host", e.Name));
            else
            {
                try { await Task.Run(() => { Client.CloseClient(); StreamClients.RemoveMoonlightHost(e); }); }
                catch (Exception ex)
                {
                    Log.Warn("hosts", "moonlight record not removed", ("host", e.Name), ("error", ex.Message));
                    ShowToast("Could not remove Moonlight's record of the host");
                }
            }
        }
        _hosts.Remove(e);
        var rest = _hosts.Entries(StreamClients.KnownHostEntries(_settings.Client));
        if (!rest.Any(h => h.Is(_settings.Host)))
        {
            _settings.Apply("host", rest.FirstOrDefault()?.Name ?? "");
            _settings.Save();
            ApplySettings();
        }
        RefreshClientOptions();
        LeaveHostMenu(null);
        ShowToast($"Deleted {e.Title}");
    }

    /// <summary>Starts a stream from the home screen, of <paramref name="app"/> when given. The home screen goes away first so it does not cover the client.</summary>
    void StartFromHome(string? app = null)
    {
        if (_streamingUp) { ShowToast("A stream is already running"); return; }
        if (app != null)
        {
            _settings.Apply("app", StreamClients.AppId(app));
            _settings.Save();
            ApplySettings();
        }
        Act($"home-stream {Client.Settings.Host} {StreamClients.AppName(_settings.App)}");
        CloseOverlay(restoreFocus: false);
        LaunchStream("home");
    }

    bool StreamSuppressed(string why)
    {
        var skip = Path.Combine(AgentSettings.Dir, "skip-stream-once");
        if (File.Exists(skip)) { try { File.Delete(skip); } catch { } Log.Info("wake", "test flag: stream launch suppressed (skip-stream-once)", ("why", why)); return true; }
        if (_opt.NoStream || _opt.DryRun) { Log.Info("wake", "stream launch suppressed (--no-stream)", ("why", why)); return true; }
        return false;
    }

    void LaunchStream(string why)
    {
        if (StreamSuppressed(why)) return;
        StartStream();
    }

    /// <summary>Starts the configured stream and holds the watchdog off while it connects. False when it could not be started.</summary>
    bool StartStream()
    {
        _streamGraceUntil = DateTime.Now.AddSeconds(StreamGraceSeconds);
        var started = _settings.Client == "moonlight" && StreamClients.Launch(Client.Settings) is { } cmd ? LaunchWithSplash(cmd) : Client.Launch();
        if (started) return true;
        _streamGraceUntil = DateTime.MinValue;
        return false;
    }

    // ---------------- connecting screen ----------------

    /// <summary>One Moonlight launch behind the full screen connecting page.</summary>
    sealed class SplashSession
    {
        public SplashWindow Win = null!;
        public Process? Proc;
        public DispatcherTimer Timer = null!;
        public DateTime Started = DateTime.Now;
        public DateTime? EndAt;
        public bool Seen, Connected, Failed, Lost;
        public string Message = "";
        public int Lines;
    }

    SplashSession? _sp;

    /// <summary>
    /// Starts Moonlight with its output captured and covers its window with the connecting page, which shows the stage Moonlight
    /// reports. The page goes away when the connection is up, when Moonlight fails or exits, or after a time limit.
    /// </summary>
    bool LaunchWithSplash(StreamClients.Command cmd)
    {
        var host = HostList().FirstOrDefault(h => h.Is(_settings.Host))?.Title ?? _settings.Host;
        var sp = new SplashSession { Win = new SplashWindow() };
        sp.Win.Open(StreamClients.AppName(_settings.App), "on " + host, "Starting Moonlight...");
        sp.Proc = StreamClients.StartCaptured(cmd, "launch the stream", line =>
        {
            if (Interlocked.Increment(ref sp.Lines) <= 300) Log.Info("moonlight", "output", ("line", line));
            OnMouseLine(line);
            Application.Current.Dispatcher.BeginInvoke(() => OnMoonlightLine(sp, line));
            if (StreamStatus.IsTermination(line)) Application.Current.Dispatcher.BeginInvoke(() => _ = StreamLostAsync(sp));
        });
        if (sp.Proc == null) { sp.Win.Dismiss(null); return false; }
        sp.Timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        sp.Timer.Tick += (_, _) => SplashTick(sp);
        sp.Timer.Start();
        _sp = sp;
        UpdateMusic();
        Sounds.Play(Snd.StreamStart);
        return true;
    }

    /// <summary>Moonlight is the only one that knows its mouse mode: the record follows the line it logs when the mode toggles.</summary>
    public void OnMouseLine(string line)
    {
        if (MouseMode.FromOutput(line) is not { } on) return;
        Log.Info("moonlight", "mouse emulation", ("on", on));
        Application.Current.Dispatcher.BeginInvoke(() => Mouse.Set(on));
    }

    void OnMoonlightLine(SplashSession sp, string line)
    {
        if (_sp != sp || StreamStatus.Parse(line) is not { } u) return;
        sp.Seen = true;
        sp.Win.SetStatus(u.Text);
        switch (u.Phase)
        {
            case StreamPhase.Connected:
                sp.Connected = true;
                sp.EndAt ??= DateTime.Now.AddSeconds(1); // the first frame needs a moment to show
                break;
            case StreamPhase.Failed:
                sp.Failed = true;
                sp.Message = u.Text;
                sp.EndAt = DateTime.Now.AddSeconds(4);
                break;
        }
    }

    /// <summary>
    /// When the host or the network ends a stream, Moonlight leaves an error dialog up and keeps running until someone clicks
    /// it (the dialog has no switch to turn it off). A graceful end exits by itself, so only a client still running after a
    /// short wait is closed, and the home screen opens.
    /// </summary>
    async Task StreamLostAsync(SplashSession sp)
    {
        // While the connecting page is up, a termination is a failed start and the page handles it.
        if (_sp == sp || sp.Lost || sp.Proc is not { } p) return;
        sp.Lost = true;
        Log.Info("stream", "connection terminated");
        await Task.Delay(StreamLostWaitMs);
        if (p.HasExited) return;
        Log.Info("stream", "client still open after the connection ended; closing it");
        try { p.Kill(); } catch (Exception ex) { Log.Warn("client", "close failed", ("process", "Moonlight"), ("error", ex.Message)); }
        if (Bar.IsOpen) CloseBar(restoreFocus: false);
        OpenHome("stream-lost");
        ShowToast("The connection to the host was lost", seconds: 6);
    }

    void SplashTick(SplashSession sp)
    {
        if (_sp != sp) return;
        sp.Win.Raise(); // a fullscreen stream window is topmost too; keep the page above it
        var secs = (DateTime.Now - sp.Started).TotalSeconds;
        if (sp.Proc is { HasExited: true })
        {
            Log.Info("splash", "client exited", ("connected", sp.Connected), ("seconds", (int)secs));
            if (sp.Connected) EndSplash(sp);
            else FailSplash(sp, sp.Message.Length > 0 ? sp.Message : "Moonlight closed before the stream started");
        }
        else if (sp.EndAt is { } at && DateTime.Now >= at)
        {
            if (sp.Failed) FailSplash(sp, sp.Message);
            else EndSplash(sp);
        }
        else if (secs > (sp.Seen ? 60 : 20))
        {
            // Without a connection signal there is no telling whether the stream is up; stop covering Moonlight.
            Log.Warn("splash", "time limit", ("seen", sp.Seen), ("seconds", (int)secs));
            EndSplash(sp);
        }
    }

    /// <summary>Removes the page and hands focus to the stream window.</summary>
    void EndSplash(SplashSession sp)
    {
        sp.Timer.Stop();
        _sp = null;
        Sounds.EndStreamStart();
        UpdateMusic();
        Log.Info("splash", "done", ("seconds", (int)(DateTime.Now - sp.Started).TotalSeconds));
        sp.Win.Dismiss(() =>
        {
            if (sp.Proc is not { HasExited: false } p) return;
            p.Refresh();
            ForegroundWindow.Force(p.MainWindowHandle);
        });
    }

    void FailSplash(SplashSession sp, string why)
    {
        sp.Timer.Stop();
        _sp = null;
        Sounds.EndStreamStart();
        UpdateMusic();
        Log.Warn("splash", "stream did not start", ("why", why));
        sp.Win.Dismiss(null);
        Client.StopStream();
        _streamGraceUntil = DateTime.MinValue;
        OpenHome("stream-failed");
        ShowToast(why);
    }

    void CancelSplash()
    {
        if (_sp is not { } sp) return;
        sp.Timer.Stop();
        _sp = null;
        Sounds.EndStreamStart();
        UpdateMusic();
        Log.Info("splash", "cancelled");
        sp.Win.Dismiss(null);
        Client.StopStream();
        _streamGraceUntil = DateTime.MinValue;
        OpenHome("stream-cancelled");
    }

    void OnPowerMode(object? sender, PowerModeChangedEventArgs e)
    {
        _endWatcher.PowerEvent();
        if (e.Mode == PowerModes.Suspend)
        {
            Log.Info("power", "suspend");
            Application.Current.Dispatcher.BeginInvoke(() => CloseOverlay(restoreFocus: false));
        }
        else if (e.Mode == PowerModes.Resume)
        {
            Log.Info("power", "resume");
            Application.Current.Dispatcher.BeginInvoke(() => _ = WakeFlowAsync());
        }
    }

    /// <summary>
    /// After wake: the stream starts, or, when that is off or fails and console mode is on, the home screen opens.
    /// A stream that survived the sleep is left alone.
    /// </summary>
    public async Task WakeFlowAsync()
    {
        WakeFlows++;
        Log.Info("wake", "start");
        _homeMissingSeconds = 0;
        await Task.Delay(TimeSpan.FromSeconds(2));
        if (await Task.Run(Client.Streaming)) { Log.Info("wake", "a stream is already running; not starting another"); return; }
        if (!_settings.StreamOnWake) Log.Info("wake", "stream after wake is off (setting)");
        else if (!StreamSuppressed("wake"))
        {
            Log.Info("wake", "launching the stream", ("client", Client.Name), ("host", Client.Settings.Host), ("app", _settings.App));
            if (StartStream()) return;
        }
        if (_settings.ConsoleMode) OpenHome("wake");
    }

    /// <summary>In console mode, if nothing has been running or shown for a while, open the home screen.</summary>
    void Watchdog()
    {
        CheckStreamEnd();
        if (!_streamingUp && _pad.Connected) _pad.Disconnect();
        if (_streamingUp) _streamGraceUntil = DateTime.MinValue;
        UpdateMusic();
        GuardFrame();
        if (!_settings.ConsoleMode || Overlay.IsOpen || _opt.NoWatchdog || _streamingUp || DateTime.Now < _streamGraceUntil) { _homeMissingSeconds = 0; return; }
        if (++_homeMissingSeconds < _settings.HomeAfterSeconds) return;
        _homeMissingSeconds = 0;
        HomeReopens++;
        Log.Info("watchdog", "no stream and no home screen; opening it", ("after_s", _settings.HomeAfterSeconds));
        OpenHome("watchdog");
    }

    /// <summary>
    /// While the frame is open it stays on top and takes the focus back from other windows. A running stream and a first run
    /// install may cover it; a stream that is still starting and the bar keep the focus where it is.
    /// </summary>
    void GuardFrame()
    {
        if (!Overlay.IsOpen) { _frontRefused = false; return; }
        if (_streamingUp || _installing) { Overlay.YieldFront(); return; }
        Overlay.Topmost = true;
        if (_sp != null || Bar.IsOpen || DateTime.Now < _streamGraceUntil || Overlay.HasForeground) { _frontRefused = false; return; }
        var ok = Overlay.TakeFront();
        if (ok || !_frontRefused) Log.Info("overlay", "focus taken back", ("ok", ok));
        _frontRefused = !ok;
    }

    /// <summary>Once a second: when a stream has ended, leave Big Picture on the host and maybe put the host to sleep.</summary>
    void CheckStreamEnd()
    {
        var actions = _endWatcher.Update(_streamingUp, Client.Settings);
        if (actions.Count == 0) return;
        Act("stream-end " + string.Join(",", actions));
        var settings = Client.Settings;
        _ = Task.Run(() => StreamEndWatcher.Run(actions, settings, _opt.DryRun));
    }

    /// <summary>Tests: pretend a stream is (or isn't) running.</summary>
    public void FakeStreaming(bool? on)
    {
        _fakeStreaming = on;
        Probe();
    }

    public object Snapshot() => new
    {
        overlayOpen = Overlay.IsOpen,
        overlayForeground = Overlay.HasForeground,
        overlayTopmost = Overlay.IsOpen && Overlay.Topmost,
        barOpen = Bar.IsOpen,
        barKeyboard = BarModel.KeyboardOpen,
        hostKeys = HostKeysSent,
        taskManager = TaskManagerSent,
        barMenu = Bar.IsOpen && BarModel.MenuOpen,
        barOption = Bar.IsOpen && BarModel.OptionsOpen ? BarModel.SelectedOption.Key : "",
        barOptionValue = Bar.IsOpen && BarModel.OptionsOpen ? BarModel.SelectedOption.Value : "",
        guideSent = GuideSent,
        sounds = Sounds.Recent,
        soundCount = Sounds.Count,
        music = Sounds.MusicPlaying,
        background = _settings.Background,
        colourScheme = _settings.ColourScheme,
        scheme = Scheme.Current.Id,
        customMain = _settings.CustomMain,
        customGlow = _settings.CustomGlow,
        customAccent = _settings.CustomAccent,
        customCursor = _settings.CustomCursor,
        cursorColour = Hsv.Hex(Scheme.Current.Pointer),
        cursorSize = _settings.CursorSize,
        cursorStyle = _settings.CursorStyle,
        cursorHidden = Overlay.Pointer.Hidden,
        pickerOpen = Model.Picker.IsOpen,
        pickerShown = Model.ShowPicker,
        pickerFocus = Model.Picker.Focus.ToString().ToLowerInvariant(),
        pickerHex = Model.Picker.HexDigits,
        pickerBrightness = Math.Round(Model.Picker.Val * 100),
        backdrop = Overlay.BackdropMode,
        backdropRunning = Overlay.BackdropRunning,
        intro = _intro,
        splash = _sp != null,
        page = Model.Page,
        powerSelected = Model.IsPower ? Model.PowerSelected.Id.ToString() : "",
        armed = Model.PowerItems.Where(i => i.IsArmed).Select(i => i.Id.ToString()).ToArray(),
        depth = Model.Depth,
        crumbs = Model.Crumbs.Select(c => c.Title).ToArray(),
        crumbsFocused = Model.CrumbsFocused,
        crumbIndex = Model.CrumbIndex,
        tabsFocused = Model.TabsFocused,
        contentFocused = Model.ContentFocused,
        tabStates = Model.Tabs.Select(t => t.State).ToArray(),
        tabIndex = Model.TabIndex,
        lastAction = LastAction,
        mouseMode = Mouse.Enabled,
        mousePrompt = _badge.Prompting,
        consoleMode = _settings.ConsoleMode,
        client = _settings.Client,
        controller = Input.ActiveSource,
        inputKind = Input.LastKind.ToString(),
        legend = Model.Legend.Expand("{A} {B} {View}"),
        mouseHint = _badge.Text,
        keepAwakeCalls = Input.KeepAwakeCount,
        toast = Model.ToastVisible ? Model.Legend.Expand(Model.Toast) : "",
        wakeFlows = WakeFlows,
        host = _settings.Host,
        hosts = _hosts.Hosts.ToArray(),
        pairing = Model.IsPair ? Model.Legend.Expand(Model.Pair.Status) : "",
        app = _settings.App,
        games = Model.Games.Tiles.Select(t => t.Name).ToArray(),
        gamesStatus = Model.IsApps ? Model.Games.Status : "",
        gameSelected = Model.IsApps ? Model.Games.Selected?.Name ?? "" : "",
        keyboard = Model.IsKeyboard,
        keyboardText = Model.IsKeyboard ? Model.Osk.Text : "",
        selectedSetting = Model.ShowSettings ? Model.Settings.Selected.Key : "",
        settingValue = Model.ShowSettings ? Model.Settings.Selected.Value : "",
        settingsArea = Model.Settings.Area,
        guideHoldMs = _gestures.GuideHoldMs,
        comboHoldMs = _gestures.ComboHoldMs,
        guideEnabled = _gestures.GuideEnabled,
        homeReopens = HomeReopens,
        startup = _settings.Startup,
        homeHosts = Model.Home.Hosts.Select(t => t.Name).ToArray(),
        homeKeys = Model.Home.Hosts.Select(t => t.Key).ToArray(),
        hostMenu = Model.IsHostMenu ? Model.HostMenu.Mode.ToString().ToLowerInvariant() : "",
        hostMenuItem = Model.IsHostMenu ? Model.HostMenu.Selected.Title : "",
        hostMenuItems = Model.IsHostMenu ? Model.HostMenu.Items.Select(i => i.Title).ToArray() : [],
        hostMenuReady = Model.HostMenu.DeleteReady,
        selectHeld = _selHeld,
        homeHost = Model.IsHome ? Model.Home.Selected?.Name ?? "" : "",
    };

    public void SetConsoleMode(bool on)
    {
        _settings.ConsoleMode = on;
        _settings.Save();
        ShowApplicableSettings();
    }

    /// <summary>One time system setup, then a look for the Moonlight program. Not run in test instances; dry-run only logs.</summary>
    void RunFirstRun()
    {
        if (_opt.DryRun) { Log.Info("action", "dry-run: first run"); return; }
        try { FirstRun.Apply(); }
        catch (Exception ex) { Log.Error("firstrun", "setup failed", ex); }
        _ = InstallMissingAsync();
    }

    /// <summary>Moonlight (when it is the client), then the Guide button driver, one after the other so the UAC prompts do not collide.</summary>
    async Task InstallMissingAsync()
    {
        if (_settings.Client == "moonlight") await CheckMoonlightAsync();
        await CheckViGemAsync();
    }

    async Task CheckViGemAsync()
    {
        if (FirstRun.ViGemInstalled) return;
        if (FirstRun.FindViGemInstaller() == null)
        {
            Log.Warn("firstrun", FirstRun.ViGemMissingText);
            if (FirstRun.TakeViGemMissingNote()) ShowToast("Guide driver missing. See Settings, Health");
            return;
        }
        if (!FirstRun.TakeViGemAttempt()) return;
        ShowToast("Installing the Guide button driver. Accept the Windows prompt");
        var ok = await RunInstallAsync(() => FirstRun.InstallViGemAsync());
        ShowToast(ok ? "Guide button driver installed" : "Guide button driver install failed");
    }

    async Task CheckMoonlightAsync()
    {
        if (await FirstRun.MoonlightInstalledAsync()) return;
        Log.Warn("firstrun", "moonlight not found");
        if (!FirstRun.TakeInstallAttempt()) { ShowToast("Moonlight is not installed"); return; }
        ShowToast("Installing Moonlight. Accept the Windows prompt");
        var ok = await RunInstallAsync(() => FirstRun.InstallMoonlightAsync());
        ShowToast(ok ? "Moonlight installed" : "Moonlight install failed. Install it from moonlight-stream.org");
    }

    async Task<bool> RunInstallAsync(Func<Task<bool>> install)
    {
        _installing = true;
        GuardFrame();
        try { return await install(); }
        finally { _installing = false; }
    }

    // ---------------- settings page ----------------

    /// <summary>Shows the Settings page with the current values.</summary>
    void OpenSettings()
    {
        var st = Model.Settings;
        foreach (var item in st.Items.Where(i => i.Scope == SettingScope.Agent && i.Key is not ("client" or "audio-device")))
        {
            if (item.IsText) item.SetText(_settings.Get(item.Key));
            else item.Show(_settings.Get(item.Key));
        }
        RefreshClientOptions();
        RefreshAudioOptions();
        ShowGuideToHost();
        ShowApplicableSettings();
        st.Show("");
        Model.Page = "settings";
    }

    /// <summary>The value is Punktfunk's own, so it is read from Punktfunk's settings and only while that is the client.</summary>
    void ShowGuideToHost()
    {
        if (_settings.Client == "punktfunk") Model.Settings.Item("guide-to-host").Show(StreamClients.GuideGoesToHost() == false ? "off" : "on");
    }

    /// <summary>Streaming clients that are installed (plus the current one and Custom), and the host rows of Host management.</summary>
    void RefreshClientOptions()
    {
        var st = Model.Settings;
        var clients = StreamClients.Ids.Where(id => id == _settings.Client || StreamClients.IsInstalled(id)).ToList();
        st.Item("client").SetOptions(clients.Select(id => (StreamClients.DisplayName(id), id)), _settings.Client);
        RefreshHostRows();
    }

    /// <summary>Lists the hosts under Add host in Host management, with the selection on <paramref name="focus"/> (a machine name) when given.</summary>
    void RefreshHostRows(string? focus = null) =>
        Model.Settings.SetHosts(HostList().Select(h => (h.Name, h.Title, h.Detail)), focus is null ? null : SettingsModel.HostRowPrefix + focus);

    /// <summary>System default plus the active playback devices, and the chosen device even when it is unplugged.</summary>
    void RefreshAudioOptions()
    {
        var names = Audio.RenderEndpoints().Where(e => e.Active).Select(e => e.Name).Distinct().ToList();
        if (_settings.AudioDeviceMatch.Length > 0 && !names.Contains(_settings.AudioDeviceMatch)) names.Insert(0, _settings.AudioDeviceMatch);
        Model.Settings.Item("audio-device").SetOptions([("System default", ""), .. names.Select(n => (n, n))], _settings.AudioDeviceMatch);
    }

    /// <summary>Makes the chosen device the default, or undoes an earlier change when System default is chosen. Skipped in dry-run.</summary>
    void ApplyAudio()
    {
        if (_opt.DryRun) return;
        var match = _settings.AudioDeviceMatch;
        if (match.Length == 0)
        {
            if (_settings.AudioRestoreId.Length == 0) return;
            Log.Info("audio", Audio.SetDefaultById(_settings.AudioRestoreId));
            _settings.AudioRestoreId = "";
            _settings.Save();
            return;
        }
        if (Audio.IsDefault(match)) return;
        if (_settings.AudioRestoreId.Length == 0)
        {
            _settings.AudioRestoreId = Audio.DefaultId(0) ?? "";
            _settings.Save();
        }
        Log.Info("audio", Audio.SetDefault(match));
    }

    void HandleSettings(Cmd cmd)
    {
        var st = Model.Settings;
        var item = st.Selected;
        switch (cmd)
        {
            case Cmd.Up:
                if (!st.AtTop) st.Move(-1);
                else if (Model.IsArea) Model.FocusCrumbs();
                else Model.FocusTabs();
                break;
            case Cmd.Down: st.Move(1); break;
            case Cmd.Left: if (item.Step(-1)) Commit(item); break;
            case Cmd.Right: if (item.Step(1)) Commit(item); break;
            case Cmd.Select:
                if (item.IsText) EditText(item.Title, item.Value, item.MaxLength, text => { item.SetText(text); Commit(item); });
                else if (item.IsAction) RunAction(item.Key);
                // Toggles on/off and walks forward through other choices, wrapping at the end.
                else if (item.Next()) Commit(item);
                break;
            case Cmd.Back:
                if (Model.IsArea) Leave(); else GoUp();
                break;
        }
    }

    /// <summary>Opens a sub menu of Settings: its rows replace the list and the breadcrumb shows where it is.</summary>
    void OpenArea(string area)
    {
        Act("settings-" + area);
        if (area == "hosts") RefreshHostRows();
        Model.Settings.Show(area);
        Model.Push("area", SettingsModel.AreaTitle(area));
    }

    void RunAction(string key)
    {
        switch (key)
        {
            case var k when k.StartsWith("area-"):
                OpenArea(k["area-".Length..]);
                break;
            case "about":
                Act("about");
                Overlay.ResetAbout();
                Model.Push("about", "About");
                break;
            case "health":
                Act("health");
                Model.Push("health", "Health");
                _ = LoadHealthAsync();
                break;
            case "add-host": OpenAddHost(); break;
            case "custom-main" or "custom-glow" or "custom-accent" or "custom-cursor": OpenPicker(key); break;
            case var k when k.StartsWith(SettingsModel.HostRowPrefix):
                OpenHostMenu(FindHost(k[SettingsModel.HostRowPrefix.Length..]), fromSettings: true);
                break;
        }
    }

    /// <summary>Loads the selected host's apps into the games model. True when there are apps to show.</summary>
    async Task<bool> LoadGamesAsync(CancellationToken ct)
    {
        var cmd = StreamClients.ListCommand(Client.Settings)!;
        var (code, output) = await Client.RunOutputAsync(cmd, TimeSpan.FromSeconds(20), ct);
        if (ct.IsCancellationRequested) return false;
        var names = code == 0 ? StreamClients.ParseAppList(output) : new List<string>();
        Log.Info("games", "listed", ("host", Client.Settings.Host), ("code", code), ("apps", names.Count));
        if (code == 0) Model.Games.Show(names, StreamClients.AppName(_settings.App));
        else Model.Games.Fail(code == -1 ? "No answer in time, or Moonlight was not found" : $"The list failed (code {code}). Is the host paired?");
        return code == 0 && names.Count > 0;
    }

    void CancelGames()
    {
        _gamesCts?.Cancel();
        _gamesCts = null;
    }

    /// <summary>Stores the host and selects it, then asks for a name. For clients that pair in their own app.</summary>
    void AddHost(string host)
    {
        var added = _hosts.Add(host)!;
        Act("add-host " + added);
        Adopt(added);
        NameHost(added);
    }

    /// <summary>
    /// The typed address of the Manual choice. Moonlight pairs first and the host is stored when that works; the other
    /// clients pair in their own app, so the host is stored at once.
    /// </summary>
    void AddManual(string text)
    {
        if (HostStore.Clean(text) is not { } addr) { ShowToast("Not a valid host name or address"); return; }
        BeginAdd(addr);
    }

    void BeginAdd(string addr, string announced = "")
    {
        _addFirst = HostList().Count == 0;
        _addName = announced;
        if (_settings.Client != "moonlight") { AddHost(addr); return; }
        _addHost = addr;
        Model.Push("pair", "Pair host");
        RunPairing(addr);
    }

    /// <summary>Looks for hosts on the network and lists them on the Auto find screen; Manual stays available meanwhile.</summary>
    void RunFind()
    {
        CancelFind();
        _found = [];
        Model.HostMenu.ShowFind(null);
        _findCts = new();
        _ = FindAsync(_findCts.Token);
    }

    async Task FindAsync(CancellationToken ct)
    {
        // A dry run never touches the network.
        var all = _opt.DryRun ? new List<FoundHost>() : await Mdns.ScanAsync(TimeSpan.FromSeconds(3), ct);
        if (ct.IsCancellationRequested) return;
        _found = all.Where(f => !HostList().Any(h => h.Is(f.Address))).ToList();
        Log.Info("find", "listed", ("found", all.Count), ("new", _found.Count));
        Model.HostMenu.ShowFind(_found);
    }

    void CancelFind()
    {
        _findCts?.Cancel();
        _findCts = null;
    }

    /// <summary>Stores a host that paired, selects it and draws the home page again with it. The screens stay as they are.</summary>
    void Adopt(string host)
    {
        SelectHost(host);
        RefreshClientOptions();
        Model.Home.Show(HostList(), host);
    }

    /// <summary>Leaves the pairing page and the Add host choice, back to the home page or Host management.</summary>
    void FinishAdd(string host)
    {
        if (Model.IsPair) Leave();
        while (Model.IsHostMenu && Model.HostMenu.IsAdd) Leave();
        if (Model.IsHome) ShowHome(host);
    }

    void HandlePair(Cmd cmd)
    {
        if (cmd == Cmd.Back)
        {
            // The host is stored once pairing worked, so B then skips the name and ends the flow.
            if (_addHost is { } done && Model.Pair.Ok) FinishAdd(done);
            else Leave();
            return;
        }
        if (cmd != Cmd.Select || Model.Pair.Busy) return;
        if (_addHost is not { } addr) Leave();
        else if (Model.Pair.Ok) NameHost(addr);
        else RunPairing(addr);
    }

    /// <summary>
    /// The last step of Add host: the friendly name, offered with the name the host announced when auto find gave one. Done with
    /// an empty name or Cancel keeps no friendly name; neither blocks the flow.
    /// </summary>
    void NameHost(string host)
    {
        var shown = HostStore.CleanAlias(_addName);
        EditText("Name this host", shown, 40, name => EndAdd(host, name), () => EndAdd(host, ""));
    }

    /// <summary>
    /// Stores the name and ends the flow: on a new install an end screen says where more hosts are added, otherwise the
    /// flow closes at once on the screen it came from.
    /// </summary>
    void EndAdd(string host, string name)
    {
        var e = HostList().FirstOrDefault(h => h.Is(host)) ?? new HostEntry(host);
        if (name.Length > 0 && !e.Is(name))
        {
            _hosts.SetAlias(e, name);
            Act("name-host " + e.Name);
        }
        var now = HostList().FirstOrDefault(h => h.Is(host)) ?? e;
        Model.Home.Show(HostList(), now.Name);
        RefreshHostRows();
        if (_addFirst)
        {
            _addedHost = now.Name;
            Model.Added.Show(now.Title);
            Model.Push("added");
            return;
        }
        ShowToast($"Added {now.Title}");
        FinishAdd(now.Name);
    }

    /// <summary>The end screen of a first host: A or B closes the flow.</summary>
    void HandleAdded(Cmd cmd)
    {
        if (cmd is not (Cmd.Select or Cmd.Back)) return;
        var host = _addedHost;
        _addedHost = "";
        Leave();
        FinishAdd(host);
    }

    /// <summary>Tests: finishes the pairing on screen as if the host had accepted the PIN.</summary>
    public void FakePaired()
    {
        if (Model.IsPair && _addHost is { } host) PairSucceeded(host);
    }

    /// <summary>Pairing from a host's menu: the host is already in the list.</summary>
    void StartPairing(string host)
    {
        if (_settings.Client != "moonlight") { ShowToast($"Pairing is done in {Client.Name}"); return; }
        host = SelectHost(host);
        Model.Push("pair", "Pair host");
        RunPairing(host);
    }

    /// <summary>
    /// Shows a PIN and runs Moonlight's pairing with its window hidden; the person enters the PIN on the host's web page.
    /// A new PIN each time, so a retry never reuses one the host may have rejected.
    /// </summary>
    void RunPairing(string host)
    {
        var cmd = StreamClients.PairCommand(Client.Settings with { Host = host }, StreamClients.NewPin())!;
        Model.Pair.Start(host, cmd.Args[^1]);
        Act("pair-start " + host);
        if (_opt.DryRun) { Log.Info("action", "dry-run: pair"); Model.Pair.Finish("Dry run: pairing was not started" + RetryHint); return; }
        _pairCts?.Cancel();
        _pairCts = new();
        _ = PairAsync(host, cmd, _pairCts.Token);
    }

    string RetryHint => _addHost != null ? ". Press {A} to try again" : "";

    async Task PairAsync(string host, StreamClients.Command cmd, CancellationToken ct)
    {
        var (code, output) = await Client.RunOutputAsync(cmd, TimeSpan.FromSeconds(120), ct);
        if (ct.IsCancellationRequested) return;
        Log.Info("pair", "finished", ("host", host), ("code", code), ("output", output.Trim().Length > 400 ? output.Trim()[..400] : output.Trim()));
        if (code != 0)
        {
            Model.Pair.Finish((code == -1 ? "No answer in time, or Moonlight was not found" : $"Pairing did not finish (code {code})") + RetryHint);
            return;
        }
        PairSucceeded(host);
    }

    void PairSucceeded(string host)
    {
        Act("pair " + host);
        if (_addHost != null)
        {
            _hosts.Add(host);
            Adopt(host);
            Model.Pair.Finish($"Paired with {host}. Press {{A}} to continue", ok: true);
        }
        else Model.Pair.Finish($"Paired with {host}", ok: true);
        RefreshClientOptions();
        RefreshChips(force: true);
    }

    /// <summary>Stops a pairing in progress and ends the Add host flow that started it.</summary>
    void EndPairing()
    {
        _pairCts?.Cancel();
        _pairCts = null;
        _addHost = null;
        _addFirst = false;
        _addName = "";
        _addedHost = "";
    }

    /// <summary>Saves one changed setting.</summary>
    void Commit(SettingItem item)
    {
        Act($"setting {item.Key}={item.Value}");
        switch (item.Scope)
        {
            case SettingScope.Agent:
                _settings.Apply(item.Key, item.Value);
                _settings.Save();
                ApplySettings();
                if (item.Key == "client") { RefreshClientOptions(); ShowGuideToHost(); }
                if (item.Key == "audio-device") ApplyAudio();
                ShowToast($"{item.Title}: {item.ValueLabel}");
                return;
            case SettingScope.Special when item.Key == "guide-to-host":
                if (_opt.DryRun) { Log.Info("action", "dry-run: guide-to-host " + item.Value); ShowToast($"{item.Title}: {item.ValueLabel}"); return; }
                if (StreamClients.SetGuideGoesToHost(item.Value == "on")) ShowToast($"{item.Title}: {item.ValueLabel}");
                else
                {
                    ShowGuideToHost();
                    ShowToast("Punktfunk settings not found. Open Punktfunk once, then try again");
                }
                return;
        }
    }

    public void Dispose()
    {
        SystemEvents.PowerModeChanged -= OnPowerMode;
        CompositionTarget.Rendering -= OnIntroFrame;
        _introLimit.Stop();
        _hotKey?.Dispose();
        Sounds.Stop();
        _probe.Dispose();
        Input.Dispose();
        _pad.Dispose();
    }
}
