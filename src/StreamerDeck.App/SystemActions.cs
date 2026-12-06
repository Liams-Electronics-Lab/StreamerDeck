using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using StreamerDeck.App.Overlay;
using StreamerDeck.Core;

namespace StreamerDeck.App;

public sealed class AgentSettings
{
    /// <summary>Console mode: the streaming client's home screen is kept open. Off = plain desktop.</summary>
    public bool ConsoleMode { get; set; } = true;
    /// <summary>Streaming client: punktfunk, moonlight, parsec or custom (see StreamClients).</summary>
    public string Client { get; set; } = "moonlight";
    /// <summary>The host to stream from (empty = the client's default host).</summary>
    public string Host { get; set; } = "";
    /// <summary>bigpicture, desktop, or the name of an app on the host.</summary>
    public string App { get; set; } = "bigpicture";
    public string CustomLaunch { get; set; } = "";
    public string CustomProcess { get; set; } = "";
    public string CustomEnd { get; set; } = "";
    /// <summary>When a stream ends, close what it launched on the host (leave Steam Big Picture).</summary>
    public bool ExitAppOnDisconnect { get; set; } = true;
    /// <summary>When a stream ends, put the host to sleep (over SSH; see StreamClients.HostSleep).</summary>
    public bool SleepHostOnDisconnect { get; set; }
    /// <summary>A host power action of the in-stream bar has run over ssh, so the Health screen checks the ssh client.</summary>
    public bool SshUsed { get; set; }
    public string HostOs { get; set; } = "windows";
    public string HostSleepCommand { get; set; } = "";
    /// <summary>Moonlight stream quality: WIDTHxHEIGHT, frames per second and Kbps (empty or 0 = Moonlight decides), and H.264, HEVC or AV1.</summary>
    public string Resolution { get; set; } = "";
    public int Fps { get; set; }
    public int Bitrate { get; set; }
    public string Codec { get; set; } = "";
    /// <summary>Moonlight's capture of system key combos (Alt+Tab, Ctrl+Shift+Esc and so on) so they reach the host: always, fullscreen, never, or empty for Moonlight's own setting.</summary>
    public string CaptureKeys { get; set; } = "always";
    /// <summary>Audio endpoint to make the default (matched against the device name). Empty leaves the system default alone.</summary>
    public string AudioDeviceMatch { get; set; } = "";
    /// <summary>Endpoint id of the default device from before StreamerDeck first changed it, so choosing the system default again undoes the change.</summary>
    public string AudioRestoreId { get; set; } = "";
    /// <summary>Sounds for moving, selecting and going back, and for a stream that starts connecting.</summary>
    public bool UiSounds { get; set; } = true;
    public bool Music { get; set; } = true;
    /// <summary>Volume of the UI sounds in percent, relative to the Windows volume. The music has its own fixed level.</summary>
    public int UiVolume { get; set; } = 50;
    /// <summary>The picture behind the frame. Only the styles that are built are accepted.</summary>
    public string Background { get; set; } = "drift";
    public static readonly string[] BackgroundIds = ["drift", "silk", "aurora", "facets", "static"];
    /// <summary>The colours of the backgrounds, accents and start up logo. Only the schemes that are built are accepted.</summary>
    public string ColourScheme { get; set; } = "winter";
    /// <summary>The three colours of the Custom scheme as RRGGBB: the main glow, the second glow and the accent.</summary>
    public string CustomMain { get; set; } = Scheme.DefaultMain;
    public string CustomGlow { get; set; } = Scheme.DefaultGlow;
    public string CustomAccent { get; set; } = Scheme.DefaultAccent;
    /// <summary>The mouse cursor colour of the Custom scheme as RRGGBB. The built schemes bring their own.</summary>
    public string CustomCursor { get; set; } = Scheme.DefaultCursor;
    /// <summary>Side of the mouse cursor in pixels: one of <see cref="Overlay.CursorArt.Sizes"/>.</summary>
    public int CursorSize { get; set; } = Overlay.CursorArt.DefaultSize;
    /// <summary>streamerdeck draws the bundled arrow in the scheme's colour; system leaves the Windows cursor as the user has set it.</summary>
    public string CursorStyle { get; set; } = "streamerdeck";

    // Changeable from the overlay's Settings page.
    public bool GuideOpensOverlay { get; set; } = true;
    public int GuideHoldMs { get; set; } = 400;
    public int ComboHoldMs { get; set; } = 1000;
    public bool RumbleOnOpen { get; set; } = true;
    /// <summary>In-stream keyboard: size and transparency in percent, and whether Enter closes it.</summary>
    public int KeyboardSize { get; set; } = 100;
    public int KeyboardTransparency { get; set; }
    public bool KeyboardCloseOnEnter { get; set; }
    /// <summary>Hold Y and View (Back) over a stream to open the bar's keyboard. Off by default: both are a game's buttons too.</summary>
    public bool KeyboardQuickOpen { get; set; }
    public int HomeAfterSeconds { get; set; } = 15;
    public bool StreamOnWake { get; set; } = true;
    /// <summary>What StreamerDeck does when it starts: "hosts" shows the home screen, "stream" starts the configured stream.</summary>
    public string Startup { get; set; } = "hosts";
    public int OverlayTimeoutSeconds { get; set; } = 60;
    public bool KeepAwake { get; set; } = true;

    /// <summary>Keeps hand-edited values in sane ranges.</summary>
    public AgentSettings Clamp()
    {
        GuideHoldMs = Math.Clamp(GuideHoldMs, 150, 1500);
        ComboHoldMs = Math.Clamp(ComboHoldMs, 300, 3000);
        KeyboardSize = Math.Clamp(KeyboardSize, 60, 130);
        KeyboardTransparency = Math.Clamp(KeyboardTransparency, 0, 60);
        HomeAfterSeconds = Math.Clamp(HomeAfterSeconds, 5, 600);
        OverlayTimeoutSeconds = OverlayTimeoutSeconds <= 0 ? 0 : Math.Clamp(OverlayTimeoutSeconds, 10, 3600);
        UiVolume = Math.Clamp(UiVolume, 0, 100);
        if (!BackgroundIds.Contains(Background)) Background = "drift";
        if (!Scheme.IsKnown(ColourScheme)) ColourScheme = "winter";
        CustomMain = Hsv.TryParseHex(CustomMain, out var cm) ? Hsv.Hex(cm) : Scheme.DefaultMain;
        CustomGlow = Hsv.TryParseHex(CustomGlow, out var cg) ? Hsv.Hex(cg) : Scheme.DefaultGlow;
        CustomAccent = Hsv.TryParseHex(CustomAccent, out var ca) ? Hsv.Hex(ca) : Scheme.DefaultAccent;
        CustomCursor = Hsv.TryParseHex(CustomCursor, out var cc) ? Hsv.Hex(cc) : Scheme.DefaultCursor;
        CursorSize = Overlay.CursorArt.CleanSize(CursorSize);
        if (CursorStyle != "system") CursorStyle = "streamerdeck";
        if (!StreamClients.Ids.Contains(Client)) Client = "moonlight";
        if (Startup != "stream") Startup = "hosts";
        Resolution = StreamClients.CleanResolution(Resolution);
        Fps = StreamClients.CleanFps(Fps);
        Bitrate = StreamClients.CleanBitrate(Bitrate);
        Codec = StreamClients.CleanCodec(Codec);
        CaptureKeys = StreamClients.CleanCaptureKeys(CaptureKeys);
        App = App.Trim();
        if (App.Length == 0) App = "bigpicture";
        return this;
    }

    public ClientSettings ToClient() => new()
    {
        Client = Client, Host = Host, App = App, CustomLaunch = CustomLaunch, CustomProcess = CustomProcess,
        CustomEnd = CustomEnd, ExitAppOnDisconnect = ExitAppOnDisconnect, SleepHostOnDisconnect = SleepHostOnDisconnect,
        HostOs = HostOs, HostSleepCommand = HostSleepCommand,
        Resolution = Resolution, Fps = Fps, Bitrate = Bitrate, Codec = Codec, CaptureKeys = CaptureKeys,
    };

    /// <summary>The value the Settings page shows for <paramref name="key"/>.</summary>
    public string Get(string key) => key switch
    {
        "guide-opens" => OnOff(GuideOpensOverlay),
        "guide-hold" => GuideHoldMs.ToString(),
        "combo-hold" => ComboHoldMs.ToString(),
        "rumble" => OnOff(RumbleOnOpen),
        "console-mode" => OnOff(ConsoleMode),
        "home-after" => HomeAfterSeconds.ToString(),
        "stream-on-wake" => OnOff(StreamOnWake),
        "startup" => Startup,
        "overlay-timeout" => OverlayTimeoutSeconds.ToString(),
        "keep-awake" => OnOff(KeepAwake),
        "audio-device" => AudioDeviceMatch,
        "ui-audio" => OnOff(UiSounds),
        "bgm" => OnOff(Music),
        "ui-volume" => UiVolume.ToString(),
        "background" => Background,
        "colour-scheme" => ColourScheme,
        "cursor-size" => CursorSize.ToString(),
        "cursor-style" => CursorStyle,
        "client" => Client,
        "host" => Host,
        "app" => App,
        "exit-app" => OnOff(ExitAppOnDisconnect),
        "sleep-host" => OnOff(SleepHostOnDisconnect),
        "host-os" => HostOs,
        "custom-launch" => CustomLaunch,
        "kb-size" => KeyboardSize.ToString(),
        "kb-transparency" => KeyboardTransparency.ToString(),
        "kb-close-on-enter" => OnOff(KeyboardCloseOnEnter),
        "kb-quick-open" => OnOff(KeyboardQuickOpen),
        "custom-process" => CustomProcess,
        "custom-end" => CustomEnd,
        "sleep-command" => HostSleepCommand,
        "resolution" => Resolution,
        "fps" => Fps.ToString(),
        "bitrate" => Bitrate.ToString(),
        "codec" => Codec,
        "capture-keys" => CaptureKeys,
        _ => "",
    };

    /// <summary>Sets one value from the Settings page. Returns false for unknown keys.</summary>
    public bool Apply(string key, string value)
    {
        bool on = value == "on";
        int.TryParse(value, out var n);
        switch (key)
        {
            case "guide-opens": GuideOpensOverlay = on; break;
            case "guide-hold": GuideHoldMs = n; break;
            case "combo-hold": ComboHoldMs = n; break;
            case "rumble": RumbleOnOpen = on; break;
            case "console-mode": ConsoleMode = on; break;
            case "home-after": HomeAfterSeconds = n; break;
            case "stream-on-wake": StreamOnWake = on; break;
            case "startup": Startup = value; break;
            case "overlay-timeout": OverlayTimeoutSeconds = n; break;
            case "keep-awake": KeepAwake = on; break;
            case "audio-device": AudioDeviceMatch = value; break;
            case "ui-audio": UiSounds = on; break;
            case "bgm": Music = on; break;
            case "ui-volume": UiVolume = n; break;
            case "background": Background = value; break;
            case "colour-scheme": ColourScheme = value; break;
            case "cursor-style": CursorStyle = value; break;
            case "cursor-size": CursorSize = Overlay.CursorArt.CleanSize(n); break;
            case "client": Client = value; Host = StreamClients.KnownHosts(value).FirstOrDefault() ?? ""; break;
            case "host": Host = value; break;
            case "kb-size": KeyboardSize = n; break;
            case "kb-transparency": KeyboardTransparency = n; break;
            case "kb-close-on-enter": KeyboardCloseOnEnter = on; break;
            case "kb-quick-open": KeyboardQuickOpen = on; break;
            case "app": App = value; break;
            case "exit-app": ExitAppOnDisconnect = on; break;
            case "sleep-host": SleepHostOnDisconnect = on; break;
            case "host-os": HostOs = value == "linux" ? "linux" : "windows"; break;
            case "custom-launch": CustomLaunch = value.Trim(); break;
            case "custom-process": CustomProcess = value.Trim(); break;
            case "custom-end": CustomEnd = value.Trim(); break;
            case "sleep-command": HostSleepCommand = value.Trim(); break;
            case "resolution": Resolution = value; break;
            case "fps": Fps = n; break;
            case "bitrate": Bitrate = n; break;
            case "codec": Codec = value; break;
            case "capture-keys": CaptureKeys = value; break;
            default: return false;
        }
        Clamp();
        return true;
    }

    static string OnOff(bool b) => b ? "on" : "off";

    public static string Dir => UserSettingsFile.Dir;
    /// <summary>Test instances (--test-input) use their own file so a test can never change the real settings.</summary>
    public static string FileName { get; set; } = "agent.json";
    static string FilePath => Path.Combine(Dir, FileName);

    public static AgentSettings Load()
    {
        try { if (File.Exists(FilePath)) return (JsonSerializer.Deserialize<AgentSettings>(File.ReadAllText(FilePath)) ?? new()).Clamp(); }
        catch (Exception ex) { Log.Warn("settings", "unreadable; using defaults", ("error", ex.Message)); }
        return new();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { Log.Warn("settings", "save failed", ("error", ex.Message)); }
    }
}

/// <summary>Windows on screen keyboard toggle. In dry-run (tests) it is only logged.</summary>
public static class SystemActions
{
    public static bool DryRun { get; set; }

    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    /// <summary>Presses the keys together (first to last) and releases them (last to first), as typed on a keyboard. Dry run only logs.</summary>
    public static void SendChord(params byte[] keys)
    {
        if (DryRun) { Log.Info("action", "dry-run: keys", ("keys", string.Join("+", keys.Select(k => k.ToString("X2"))))); return; }
        foreach (var k in keys) keybd_event(k, 0, 0, UIntPtr.Zero);
        for (int i = keys.Length - 1; i >= 0; i--) keybd_event(keys[i], 0, 2, UIntPtr.Zero); // KEYEVENTF_KEYUP
    }

    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);

    /// <summary>Types one key with the given modifiers held. Sent with its scan code, and the arrows as extended keys, so a game reading scan codes sees the real key. Dry run only logs.</summary>
    public static void SendKey(byte vk, bool ctrl = false, bool alt = false, bool shift = false)
    {
        var mods = new List<byte>();
        if (ctrl) mods.Add(0x11);
        if (alt) mods.Add(0x12);
        if (shift) mods.Add(0x10);
        if (DryRun) { Log.Info("action", "dry-run: key", ("vk", vk.ToString("X2")), ("mods", string.Join("+", mods.Select(m => m.ToString("X2"))))); return; }
        foreach (var m in mods) KeyEvent(m, up: false);
        KeyEvent(vk, up: false);
        KeyEvent(vk, up: true);
        for (int i = mods.Count - 1; i >= 0; i--) KeyEvent(mods[i], up: true);
    }

    static void KeyEvent(byte vk, bool up)
    {
        uint flags = (up ? 2u : 0u) | (vk is >= 0x25 and <= 0x28 ? 1u : 0u); // KEYEVENTF_KEYUP, KEYEVENTF_EXTENDEDKEY for the arrows
        keybd_event(vk, (byte)MapVirtualKey(vk, 0), flags, UIntPtr.Zero);
    }

    /// <summary>Shuts this PC down now. Dry run only logs.</summary>
    public static void ShutdownThisPc()
    {
        if (DryRun) { Log.Info("action", "dry-run: shut down this PC"); return; }
        try { Process.Start(new ProcessStartInfo("shutdown", "/s /t 0") { UseShellExecute = false, CreateNoWindow = true }); }
        catch (Exception ex) { Log.Error("action", "shutdown failed", ex); }
    }
}

/// <summary>
/// Moonlight's own controller mouse mode over a stream. Holding Start on the pad toggles it inside Moonlight, which then moves
/// the host's pointer from the left stick and stops forwarding that pad. <see cref="Enabled"/> is StreamerDeck's record and
/// follows the two lines Moonlight logs when it toggles (<see cref="FromOutput"/>); the Start hold itself is not watched,
/// because Moonlight decides on release after 750 ms and a guess at that drifts. StreamerDeck does not press Start itself:
/// a hold on its virtual pad would switch the mode on for that pad, whose stick nobody moves.
/// </summary>
public sealed class MouseMode
{
    /// <summary>How long Y and X are held together to open the keyboard; a single Y press is a game's button too.</summary>
    public const int KeyboardHoldMs = 5000;

    /// <summary>How long Y and View are held together to open the keyboard when that option is on (any time over a stream, mouse mode or not).</summary>
    public const int QuickKeyboardHoldMs = 1000;

    /// <summary>How long the stream or the pad has to be missing before the record is cleared; a one tick flicker of either must not drop a mode that is still on.</summary>
    public const int GoneMs = 1500;

    public bool Enabled { get; private set; }
    long _keysDown, _quickDown;

    static readonly Regex OutputLine = new(@"\bMouse emulation (active|deactivated)\s*$", RegexOptions.IgnoreCase);

    /// <summary>
    /// What a line of Moonlight's output says about its mouse mode: true for on, false for off, null for any other line.
    /// Moonlight 6.2.0 logs exactly "Mouse emulation active" and "Mouse emulation deactivated" (gamepad.cpp) when a pad toggles;
    /// the on screen text Gamepad mouse mode active is an overlay and never reaches the log. Moonlight logs nothing when the pad
    /// it was set on disconnects, which the caller covers by clearing the record when the pad is gone.
    /// </summary>
    public static bool? FromOutput(string line) =>
        OutputLine.Match(line) is { Success: true } m ? m.Groups[1].Value.Equals("active", StringComparison.OrdinalIgnoreCase) : null;

    public event Action<bool>? Changed;
    /// <summary>Y and X held while the mode is on: the stream has no pad for the keyboard, so the owner opens the bar's own.</summary>
    public event Action? StreamKeyboardRequested;

    public void Set(bool on)
    {
        if (on == Enabled) return;
        Enabled = on;
        Log.Info("mouse", on ? "mouse mode on" : "mouse mode off");
        Changed?.Invoke(on);
    }

    /// <summary>
    /// Watches the physical pad for the keyboard holds. <paramref name="active"/> is false while a screen or the bar is open,
    /// so those holds do not count. <paramref name="now"/> is in milliseconds.
    /// </summary>
    public void Update(Input.PadState s, long now, bool active, bool quickKeyboard = false)
    {
        var keys = active && Enabled && s.Has(Input.Pad.Y) && s.Has(Input.Pad.X);
        if (!keys) _keysDown = 0;
        else if (_keysDown == 0) _keysDown = now;
        else if (now - _keysDown >= KeyboardHoldMs)
        {
            _keysDown = long.MaxValue;
            StreamKeyboardRequested?.Invoke();
        }

        // Y and View: the pad's Triangle and Share or Create map to the same two buttons. Start is not down, so it is not the open gesture.
        var quick = active && quickKeyboard && s.Has(Input.Pad.Y) && s.Has(Input.Pad.View) && !s.Has(Input.Pad.Menu);
        if (!quick) _quickDown = 0;
        else if (_quickDown == 0) _quickDown = now;
        else if (now - _quickDown >= QuickKeyboardHoldMs)
        {
            _quickDown = long.MaxValue;
            StreamKeyboardRequested?.Invoke();
        }
    }
}
