using System.Collections.ObjectModel;

namespace StreamerDeck.App.Overlay;

/// <summary>Where a setting lives: the app's own settings file, a special case with its own handler, an action that opens something, or read only.</summary>
public enum SettingScope { Agent, Special, Action, ReadOnly }

public sealed record SettingOption(string Label, string Value);

public sealed class SettingItem : Observable
{
    public string Key { get; }
    /// <summary>The name shown above the row in the detail card: the area it is listed under.</summary>
    public string Section { get; }
    /// <summary>The id of the sub menu the row is listed under, or empty for the entries of the Settings page itself.</summary>
    public string Area { get; }
    public string Title { get; }
    public string Description { get; }
    public SettingScope Scope { get; }
    /// <summary>A free text row: A opens the on screen keyboard instead of stepping through choices.</summary>
    public bool IsText { get; private init; }
    public int MaxLength { get; private init; }

    IReadOnlyList<SettingOption> _options;
    int _index;
    bool _selected, _shown = true, _inView, _divider;

    SettingItem(string key, string section, string title, string description, SettingScope scope, IReadOnlyList<SettingOption> options)
    {
        Key = key; Section = section; Area = SettingsModel.AreaOf(section); Title = title; Description = description; Scope = scope; _options = options;
    }

    public static SettingItem Choice(string key, string section, string title, string description, SettingScope scope, params (string Label, string Value)[] options) =>
        new(key, section, title, description, scope, options.Select(o => new SettingOption(o.Label, o.Value)).ToList());

    public static SettingItem OnOff(string key, string section, string title, string description, SettingScope scope) =>
        Choice(key, section, title, description, scope, ("On", "on"), ("Off", "off"));

    public static SettingItem Text(string key, string section, string title, string description, int maxLength = 200) =>
        new(key, section, title, description, SettingScope.Agent, [new SettingOption(Unset, "")]) { IsText = true, MaxLength = maxLength };

    const string Unset = "Not set";

    /// <summary>A row that opens something when A is pressed; <paramref name="button"/> is shown as its value.</summary>
    public static SettingItem Action(string key, string section, string title, string description, string button) =>
        Choice(key, section, title, description, SettingScope.Action, (button, ""));

    public IReadOnlyList<SettingOption> Options => _options;
    public bool IsBool => _options.Count == 2 && _options[0].Value == "on" && _options[1].Value == "off";
    public bool IsAction => Scope == SettingScope.Action;
    public int Index { get => _index; private set { if (Set(ref _index, value)) { Raise(nameof(ValueLabel)); Raise(nameof(HasValue)); Raise(nameof(Value)); } } }
    public string ValueLabel => _options.Count > 0 ? _options[Math.Min(_index, _options.Count - 1)].Label : "";
    public string Value => _options.Count > 0 ? _options[Math.Min(_index, _options.Count - 1)].Value : "";
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }
    /// <summary>Rows that do not apply to the current choices are hidden and skipped by navigation.</summary>
    public bool IsShown { get => _shown; set { if (Set(ref _shown, value)) Raise(nameof(IsVisible)); } }
    /// <summary>The row belongs to the list on screen (the Settings page or the open sub menu).</summary>
    public bool InView { get => _inView; set { if (Set(ref _inView, value)) Raise(nameof(IsVisible)); } }
    /// <summary>Listed and selectable: it applies to the current choices and is in the list on screen.</summary>
    public bool IsVisible => _shown && _inView;
    /// <summary>A faint line is drawn above the row: it starts a new group of the sub menu (<see cref="SettingsModel.GroupOf"/>).</summary>
    public bool DividerAbove { get => _divider; internal set => Set(ref _divider, value); }

    public bool CanChange => Scope is not (SettingScope.ReadOnly or SettingScope.Action) && _options.Count > 1;
    /// <summary>Whether left and right change the value; text and action rows have nothing to step through.</summary>
    public bool ShowArrows => CanChange && !IsText;
    /// <summary>Rows that only open something (the Settings entries) have no value to show.</summary>
    public bool HasValue => ValueLabel.Length > 0;

    /// <summary>Replaces the choices (hosts, installed clients) and shows <paramref name="current"/>.</summary>
    public void SetOptions(IEnumerable<(string Label, string Value)> options, string current)
    {
        _options = options.Select(o => new SettingOption(o.Label, o.Value)).ToList();
        _index = -1;
        Raise(nameof(Options));
        Raise(nameof(CanChange));
        Raise(nameof(ShowArrows));
        Raise(nameof(HasValue));
        Show(current);
    }

    /// <summary>Sets the text of a text row. The pill shows the start of a long value.</summary>
    public void SetText(string value)
    {
        _options = [new SettingOption(value.Length == 0 ? Unset : value.Length <= 24 ? value : value[..23] + "…", value)];
        _index = 0;
        Raise(nameof(Options));
        Raise(nameof(ValueLabel));
        Raise(nameof(Value));
    }

    /// <summary>Shows <paramref name="value"/>, or the nearest option for numbers that aren't in the list.</summary>
    public void Show(string value)
    {
        var i = _options.ToList().FindIndex(o => o.Value == value);
        if (i < 0 && double.TryParse(value, out var v) && _options.Count > 0)
            i = _options.Select((o, n) => (n, d: double.TryParse(o.Value, out var ov) ? Math.Abs(ov - v) : double.MaxValue)).MinBy(t => t.d).n;
        if (_index == Math.Max(0, i)) { Raise(nameof(ValueLabel)); Raise(nameof(Value)); }
        Index = Math.Max(0, i);
    }

    /// <summary>A: the next option, wrapping from the last back to the first. Returns true when the value changed.</summary>
    public bool Next()
    {
        if (!CanChange) return false;
        Index = (Index + 1) % _options.Count;
        return true;
    }

    /// <summary>Steps through the options (wrapping for on/off, clamped for ranges). Returns true when the value changed.</summary>
    public bool Step(int delta)
    {
        if (!CanChange) return false;
        var n = IsBool ? (Index + delta + _options.Count) % _options.Count : Math.Clamp(Index + delta, 0, _options.Count - 1);
        if (n == Index) return false;
        Index = n;
        return true;
    }
}

public sealed class SettingsModel : Observable
{
    const string Streaming = "Streaming", AppTitle = "App", Sound = "Audio", Look = "Appearance", Hosts = "Host management", Top = "Settings";

    /// <summary>The sub menus of the Settings page, in order. Health is an entry of its own that opens the Health screen.</summary>
    static readonly (string Id, string Title)[] Areas =
    [
        ("streaming", "Streaming"), ("app", "App"), ("audio", "Audio"), ("appearance", "Appearance"), ("hosts", "Host management"),
    ];

    /// <summary>The id of the sub menu with this title, or empty for the Settings page itself and for rows that are not on it.</summary>
    public static string AreaOf(string title) => Areas.FirstOrDefault(a => a.Title == title).Id ?? "";

    /// <summary>
    /// The group a row belongs to in the longer sub menus (Streaming, App, Appearance); a line is drawn where the group changes
    /// between two rows on screen. Rows with no group, and so the short sub menus, never get a line.
    /// </summary>
    public static string GroupOf(string key) => key switch
    {
        "client" or "custom-launch" or "custom-process" or "custom-end" => "client",
        "resolution" or "fps" or "bitrate" or "codec" => "video",
        "capture-keys" or "guide-to-host" => "input",
        "exit-app" or "sleep-host" or "host-os" or "sleep-command" => "end",
        "startup" or "stream-on-wake" or "console-mode" or "home-after" => "start",
        "guide-opens" or "guide-hold" or "combo-hold" or "rumble" or "keep-awake" or "overlay-timeout" => "controller",
        "background" or "colour-scheme" or "custom-main" or "custom-glow" or "custom-accent" => "colour",
        "cursor-style" or "custom-cursor" or "cursor-size" => "cursor",
        _ => "",
    };

    void UpdateDividers()
    {
        var prev = "";
        foreach (var i in Items)
        {
            if (!i.IsVisible) { i.DividerAbove = false; continue; }
            var g = GroupOf(i.Key);
            i.DividerAbove = prev.Length > 0 && g.Length > 0 && g != prev;
            prev = g;
        }
    }

    /// <summary>Rows of the hosts under Host management start with this, followed by the host's machine name.</summary>
    public const string HostRowPrefix = "host:";

    public ObservableCollection<SettingItem> Items { get; } =
    [
        SettingItem.Action("area-streaming", Top, "Streaming", "Streaming client, video quality and what happens when a stream ends.", ""),
        SettingItem.Action("area-app", Top, "App", "Start up, kiosk mode, controller and timeouts.", ""),
        SettingItem.Action("area-audio", Top, "Audio", "Playback device, UI sounds and background music.", ""),
        SettingItem.Action("area-appearance", Top, "Appearance", "The animation and the colours of the screens.", ""),
        SettingItem.Action("area-hosts", Top, "Host management", "Add a gaming PC, or edit, pair and delete the ones listed.", ""),
        SettingItem.Action("health", Top, "Health", "Checks the client, the host, drivers and Windows settings.", ""),
        SettingItem.Action("about", Top, "About", "Version, credits and licence.", ""),

        SettingItem.Choice("client", Streaming, "Streaming client", "Program used to stream from the gaming PC. The rows below change to match it.", SettingScope.Agent,
            ("Punktfunk", "punktfunk")),
        SettingItem.Text("custom-launch", Streaming, "Launch command", "Command that starts a stream: the program, then its arguments. Put quotes around a path that has spaces."),
        SettingItem.Text("custom-process", Streaming, "Stream process", "Name of a process that runs only during a stream, without .exe. If empty, StreamerDeck cannot tell that a stream is running."),
        SettingItem.Text("custom-end", Streaming, "End command", "Command that closes the app on the host. Used when Close the host app is on."),
        SettingItem.Choice("resolution", Streaming, "Resolution", "Video size requested from the host. Auto uses the Moonlight setting. Applies from the next stream.", SettingScope.Agent,
            ("Auto", ""), ("720p", "1280x720"), ("1080p", "1920x1080"), ("1440p", "2560x1440"), ("4K", "3840x2160")),
        SettingItem.Choice("fps", Streaming, "Frame rate", "Frames per second requested from the host. Auto uses the Moonlight setting. Applies from the next stream.", SettingScope.Agent,
            ("Auto", "0"), ("30", "30"), ("60", "60"), ("90", "90"), ("120", "120")),
        SettingItem.Choice("bitrate", Streaming, "Bitrate", "Video data rate. Higher looks better and needs a faster network. Auto uses the Moonlight setting. Applies from the next stream.", SettingScope.Agent,
            ("Auto", "0"), ("5 Mbps", "5000"), ("10 Mbps", "10000"), ("20 Mbps", "20000"), ("30 Mbps", "30000"), ("50 Mbps", "50000"), ("80 Mbps", "80000"), ("100 Mbps", "100000")),
        SettingItem.Choice("codec", Streaming, "Video codec", "H.264 works on most hardware. HEVC and AV1 look better at the same bitrate if both PCs support them. Auto uses the Moonlight setting. Applies from the next stream.", SettingScope.Agent,
            ("Auto", ""), ("H.264", "H.264"), ("HEVC", "HEVC"), ("AV1", "AV1")),
        SettingItem.Choice("capture-keys", Streaming, "Send system keys to the host", "Where Alt+Tab, the Windows key and Ctrl+Shift+Esc go during a stream. Always and Fullscreen only send them to the host. Never keeps them here and disables Task Manager on host in the bar. Applies from the next stream.", SettingScope.Agent,
            ("Always", "always"), ("Fullscreen only", "fullscreen"), ("Never", "never"), ("Moonlight setting", "")),
        SettingItem.OnOff("guide-to-host", Streaming, "{Guide} goes to the host", "On sends presses of the {Guide} to the host. Off keeps them on this PC. This is a Punktfunk setting and applies from the next stream.", SettingScope.Special),
        SettingItem.OnOff("exit-app", Streaming, "Close the host app", "After a stream ends, closes what it started on the host, such as Steam Big Picture. Also applies to Exit app and Shut down this PC during a stream.", SettingScope.Agent),
        SettingItem.OnOff("sleep-host", Streaming, "Sleep the host", "Puts the host to sleep 10 s after a stream ends. The default command uses SSH, so the host needs SSH key login from this PC.", SettingScope.Agent),
        SettingItem.Choice("host-os", Streaming, "Host system", "Picks the default sleep and shut down commands. On a Windows host, run powercfg /h off there so it sleeps instead of hibernating.", SettingScope.Agent,
            ("Windows", "windows"), ("Linux", "linux")),
        SettingItem.Text("sleep-command", Streaming, "Sleep command", "Replaces the default command for sleeping the host. It runs on this PC. Leave empty to use the default."),

        SettingItem.Choice("startup", AppTitle, "When StreamerDeck starts", "Show hosts opens the home screen. Start stream starts the last app picked on the selected host.", SettingScope.Agent,
            ("Show hosts", "hosts"), ("Start stream", "stream")),
        SettingItem.OnOff("stream-on-wake", AppTitle, "Start the stream after wake", "Starts a stream when this PC wakes from sleep. A stream still running after wake is left alone.", SettingScope.Agent),
        SettingItem.OnOff("console-mode", AppTitle, "Kiosk mode", "Opens the home screen again when nothing is streaming and StreamerDeck is closed. Off leaves the Windows desktop in front.", SettingScope.Agent),
        SettingItem.Choice("home-after", AppTitle, "Reopen home after", "How long to wait with no stream before the home screen opens again.", SettingScope.Agent,
            ("10 s", "10"), ("15 s", "15"), ("30 s", "30"), ("1 min", "60")),
        SettingItem.OnOff("guide-opens", AppTitle, "Hold the {Guide} to open", "Holding the {Guide} opens the home screen, or the bar during a stream.", SettingScope.Agent),
        SettingItem.Choice("guide-hold", AppTitle, "{Guide} hold time", "How long the {Guide} must be held. Some controllers, such as 8BitDo, turn off after about 2 s.", SettingScope.Agent,
            ("0.2 s", "200"), ("0.3 s", "300"), ("0.4 s", "400"), ("0.5 s", "500"), ("0.6 s", "600"), ("0.8 s", "800"), ("1 s", "1000")),
        SettingItem.Choice("combo-hold", AppTitle, "{View} + {Menu} hold time", "How long {View} and {Menu} must be held together to open the home screen, or the bar during a stream.", SettingScope.Agent,
            ("0.5 s", "500"), ("0.75 s", "750"), ("1 s", "1000"), ("1.5 s", "1500"), ("2 s", "2000")),
        SettingItem.OnOff("rumble", AppTitle, "Rumble on open", "The controller vibrates briefly when StreamerDeck or the bar opens.", SettingScope.Agent),
        SettingItem.OnOff("keep-awake", AppTitle, "Controller keeps this PC awake", "Controller input counts as activity, so this PC does not go to sleep while you play.", SettingScope.Agent),
        SettingItem.Choice("overlay-timeout", AppTitle, "Close when idle", "Closes the bar, or StreamerDeck opened over another app, after this long with no input. The home screen stays open.", SettingScope.Agent,
            ("30 s", "30"), ("1 min", "60"), ("2 min", "120"), ("5 min", "300"), ("Never", "0")),

        SettingItem.Choice("audio-device", Sound, "Audio output", "Default playback device for Windows. System default makes no change, or restores the device that was in use before StreamerDeck changed it.", SettingScope.Agent,
            ("System default", "")),
        SettingItem.OnOff("ui-audio", Sound, "UI sounds", "Plays a sound when you move, select or go back, and when a stream starts connecting. Off keeps only the sound of the bar opening.", SettingScope.Agent),
        SettingItem.OnOff("bgm", Sound, "Background music", "Plays quiet music while StreamerDeck is open and nothing is streaming.", SettingScope.Agent),
        SettingItem.Choice("ui-volume", Sound, "UI volume", "Loudness of the UI sounds compared with the Windows volume. The music keeps its own quiet level.", SettingScope.Agent,
            ("0%", "0"), ("10%", "10"), ("20%", "20"), ("30%", "30"), ("40%", "40"), ("50%", "50"), ("60%", "60"), ("70%", "70"), ("80%", "80"), ("90%", "90"), ("100%", "100")),

        SettingItem.Choice("background", Look, "Background", "The animation behind the screens. Static shows the plain backdrop and uses the least power.", SettingScope.Agent,
            ("Drift", "drift"), ("Silk", "silk"), ("Aurora", "aurora"), ("Facets", "facets"), ("Static", "static")),
        SettingItem.Choice("colour-scheme", Look, "Colour scheme", "The colours of the background, the highlights and the start up logo.", SettingScope.Agent,
            ("Winter", "winter"), ("Autumn", "autumn"), ("Spring", "spring"), ("Summer", "summer"), ("Custom", "custom")),
        SettingItem.Action("custom-main", Look, "Main colour", "The colour of the large glow in the background and of the highlight glow. Opens a colour picker.", "Pick"),
        SettingItem.Action("custom-glow", Look, "Second glow", "The colour of the smaller glow at the opposite corner of the background and of the start up logo's edge. Opens a colour picker.", "Pick"),
        SettingItem.Action("custom-accent", Look, "Accent", "The colour of selected tiles and rows, the bar and the highlighted text. Opens a colour picker.", "Pick"),
        SettingItem.Choice("cursor-style", Look, "Mouse cursor", "StreamerDeck draws its own cursor in a colour that suits the scheme. System keeps the Windows cursor as you have set it in Windows.", SettingScope.Agent,
            ("StreamerDeck", "streamerdeck"), ("System", "system")),
        SettingItem.Action("custom-cursor", Look, "Cursor colour", "The colour of the StreamerDeck cursor. Pick one that stands out from the colours above. Opens a colour picker.", "Pick"),
        SettingItem.Choice("cursor-size", Look, "Cursor size", "The size of the mouse cursor over StreamerDeck and the in stream bar. It is hidden on the home screen while the mouse is still and when you use the controller or keyboard.", SettingScope.Agent,
            ("Small", "32"), ("Medium", "48"), ("Large", "64"), ("Extra large", "100")),

        SettingItem.Action("add-host", Hosts, "Add host", "Find a gaming PC on your network or type its address. With Moonlight you then pair it with a PIN.", "Add"),
    ];

    int _index;
    public int Index
    {
        get => _index;
        set
        {
            foreach (var i in Items) i.IsSelected = false;
            Items[value].IsSelected = true;
            Set(ref _index, value);
            Raise(nameof(Selected));
        }
    }

    public SettingItem Selected => Items[_index];
    public SettingItem Item(string key) => Items.First(i => i.Key == key);

    /// <summary>The sub menu on screen: its id, or empty for the Settings page itself.</summary>
    public string Area { get; private set; } = "";

    public SettingsModel()
    {
        Show("");
    }

    /// <summary>
    /// Lists the hosts as rows under Add host, replacing the earlier ones. The selection stays on its row, or goes to
    /// <paramref name="select"/> (a row key) when that is listed.
    /// </summary>
    public void SetHosts(IEnumerable<(string Name, string Title, string Detail)> hosts, string? select = null)
    {
        var keep = Selected.Key;
        for (int i = Items.Count - 1; i >= 0; i--)
            if (Items[i].Key.StartsWith(HostRowPrefix)) Items.RemoveAt(i);
        var at = Items.IndexOf(Item("add-host")) + 1;
        foreach (var (name, title, detail) in hosts)
        {
            var info = detail.Length > 0 ? detail + ". " : "";
            Items.Insert(at++, SettingItem.Action(HostRowPrefix + name, Hosts, title, info + "{A} opens the menu for this host.", "Manage"));
        }
        Show(Area, select ?? keep);
    }

    public static readonly string[] CustomColourRows = ["custom-main", "custom-glow", "custom-accent", "custom-cursor"];
    static readonly string[] CustomRows = ["custom-launch", "custom-process", "custom-end"];
    static readonly string[] MoonlightRows = ["resolution", "fps", "bitrate", "codec", "capture-keys"];
    // Parsec gives no sign that a stream is running, so nothing happens when one ends.
    static readonly string[] StreamEndRows = ["exit-app", "sleep-host", "host-os", "sleep-command"];

    /// <summary>
    /// Hides the rows that do nothing with this client or while the switch above them is off. The host system and sleep
    /// command stay while Sleep the host is off, because the bar's power actions use them too.
    /// </summary>
    public void ShowApplicable(string client, bool kiosk, bool guideOpens, bool customColours = false, bool systemCursor = false)
    {
        foreach (var key in CustomColourRows) Item(key).IsShown = customColours;
        Item("custom-cursor").IsShown = customColours && !systemCursor;
        Item("cursor-size").IsShown = !systemCursor;
        foreach (var key in CustomRows) Item(key).IsShown = client == "custom";
        foreach (var key in MoonlightRows) Item(key).IsShown = client == "moonlight";
        foreach (var key in StreamEndRows) Item(key).IsShown = client != "parsec";
        Item("guide-to-host").IsShown = client == "punktfunk";
        Item("home-after").IsShown = kiosk;
        Item("guide-hold").IsShown = guideOpens;
        if (Selected.InView && !Selected.IsShown) Show(Area);
        UpdateDividers();
    }

    public static string AreaTitle(string id) => Areas.First(a => a.Id == id).Title;

    /// <summary>
    /// Lists the rows of a sub menu, or the Settings page itself for an empty <paramref name="area"/>, with the selection on
    /// <paramref name="select"/> when it is listed and on the first row otherwise.
    /// </summary>
    public void Show(string area, string? select = null)
    {
        Area = area;
        foreach (var i in Items) i.InView = i.Area == area;
        var n = Items.ToList().FindIndex(i => i.Key == select && i.IsVisible);
        Index = n >= 0 ? n : Items.ToList().FindIndex(i => i.IsVisible);
        UpdateDividers();
    }

    /// <summary>The selected row is the first one that can be selected: up from here leaves the list.</summary>
    public bool AtTop
    {
        get
        {
            for (int i = 0; i < _index; i++) if (Items[i].IsVisible) return false;
            return true;
        }
    }

    /// <summary>Up/down through the rows on screen, skipping hidden rows and wrapping at the ends.</summary>
    public void Move(int delta)
    {
        var i = _index;
        do { i = (i + delta + Items.Count) % Items.Count; } while (!Items[i].IsVisible);
        Index = i;
    }
}
