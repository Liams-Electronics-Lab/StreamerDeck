using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using StreamerDeck.App.Input;
using StreamerDeck.Core;

namespace StreamerDeck.App.Overlay;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }
    protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public enum ItemId { ExitApp, ShutdownPc, ExitStream, ShutdownHost, SleepHost, HostConnect, HostEdit, HostPair, HostDelete, AddAuto, AddManual, AddFound, AddRescan, HostName, HostAddress, HostCancel, HostDeleteNow }

public sealed class MenuItem(ItemId id, string glyph, string title, string description, string action, bool confirm = false, bool danger = false) : Observable
{
    public ItemId Id { get; } = id;
    public string Glyph { get; } = glyph;
    public string Title { get; } = title;
    public bool Confirm { get; } = confirm;
    public bool Danger { get; } = danger;

    bool _selected, _armed;
    string _value = "", _description = description, _action = action;
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }
    /// <summary>First A on a confirm item arms it; the second A acts.</summary>
    public bool IsArmed { get => _armed; set { if (Set(ref _armed, value)) Raise(nameof(DisplayTitle)); } }
    /// <summary>Right-aligned state, e.g. "On", "Off".</summary>
    public string Value { get => _value; set => Set(ref _value, value); }
    public string Description { get => _description; set => Set(ref _description, value); }
    /// <summary>What A does, shown at the bottom of the detail card.</summary>
    public string Action { get => _action; set => Set(ref _action, value); }
    public string DisplayTitle => IsArmed ? $"Press {{A}} again to {Title.ToLowerInvariant()}" : Title;
}

/// <summary>One tab of the top level bar (Home, Settings).</summary>
public sealed class TabItem(string title) : Observable
{
    bool _active, _focused;
    public string Title { get; } = title;
    /// <summary>The page this tab shows is the one on screen.</summary>
    public bool IsActive { get => _active; set { if (Set(ref _active, value)) Raise(nameof(State)); } }
    /// <summary>The tab bar has focus and this tab is under it.</summary>
    public bool IsFocused { get => _focused; set { if (Set(ref _focused, value)) Raise(nameof(State)); } }
    /// <summary>How the tab is drawn: Chosen (bar focused on it), Page (the page on screen, focus in the content) or Off.</summary>
    public string State => _focused ? "Chosen" : _active ? "Page" : "Off";
}

/// <summary>One step of the breadcrumb above a screen below the top level, such as Settings then Health.</summary>
public sealed class CrumbItem(string title) : Observable
{
    bool _current, _focused;
    public string Title { get; } = title;
    /// <summary>The screen on show; the crumbs before it lead back up.</summary>
    public bool IsCurrent { get => _current; set => Set(ref _current, value); }
    /// <summary>The breadcrumb has focus and this crumb is under it.</summary>
    public bool IsFocused { get => _focused; set => Set(ref _focused, value); }
}

public sealed class Chip(string label) : Observable
{
    string _label = label, _text = "checking";
    Level _level = Level.Info;
    public string Label { get => _label; set => Set(ref _label, value); }
    public string Text { get => _text; set => Set(ref _text, value); }
    public Level Level { get => _level; set => Set(ref _level, value); }
}

/// <summary>The pairing page: the PIN to enter on the host and how it is going.</summary>
public sealed class PairModel : Observable
{
    string _host = "", _pin = "", _status = "";
    bool _busy, _ok;
    public string Host { get => _host; private set => Set(ref _host, value); }
    public string Pin { get => _pin; private set => Set(ref _pin, value); }
    public string Status { get => _status; private set => Set(ref _status, value); }
    public bool Busy { get => _busy; private set => Set(ref _busy, value); }
    /// <summary>The last pairing worked.</summary>
    public bool Ok { get => _ok; private set => Set(ref _ok, value); }

    public void Start(string host, string pin)
    {
        Host = host;
        Pin = pin;
        Status = "Waiting for the PIN on the host";
        Ok = false;
        Busy = true;
    }

    public void Finish(string status, bool ok = false)
    {
        Status = status;
        Ok = ok;
        Busy = false;
    }
}

/// <summary>The last screen of Add host on a new install: the host that was added and where more are added.</summary>
public sealed class AddedModel : Observable
{
    string _host = "";
    public string Host { get => _host; private set => Set(ref _host, value); }
    public string Note { get; } = "To add another host, open Settings, then Host management, then Add host.";

    public void Show(string host) => Host = host;
}

public sealed class GameTile(string name, string detail = "", string key = "") : Observable
{
    public string Name { get; } = name;
    /// <summary>What the tile stands for when it differs from the name: a host's machine name, while the name shows its friendly name.</summary>
    public string Key { get; } = key.Length > 0 ? key : name;
    /// <summary>A smaller second line under the name, such as a host's address. Empty for none.</summary>
    public string Detail { get; } = detail;
    public bool HasDetail => Detail.Length > 0;
    bool _selected;
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }
}

/// <summary>The apps a host shares, as a grid of text tiles.</summary>
public sealed class GamesModel : Observable
{
    /// <summary>Tiles per row; the tile width in the XAML is sized for this.</summary>
    public const int Cols = 4;

    FocusGrid _grid = FocusGrid.Columns(0, Cols, wrap: false);
    string _host = "", _status = "";
    bool _busy;

    public ObservableCollection<GameTile> Tiles { get; } = [];
    public string Host { get => _host; private set { if (Set(ref _host, value)) Raise(nameof(Title)); } }
    public string Title => $"Games on {Host}";
    /// <summary>Loading, or why there is nothing to show. Empty while tiles are shown.</summary>
    public string Status { get => _status; private set { if (Set(ref _status, value)) Raise(nameof(StatusVisible)); } }
    public bool StatusVisible => _status.Length > 0;
    public bool Busy { get => _busy; private set => Set(ref _busy, value); }
    public int Index => _grid.Index;
    public GameTile? Selected => Tiles.Count == 0 ? null : Tiles[_grid.Index];

    public void Start(string host)
    {
        Tiles.Clear();
        _grid = FocusGrid.Columns(0, Cols, wrap: false);
        Host = host;
        Status = "Loading the list";
        Busy = true;
    }

    /// <summary>Fills the grid and puts focus on <paramref name="current"/> when it is in the list.</summary>
    public void Show(IReadOnlyList<string> names, string current)
    {
        Tiles.Clear();
        foreach (var n in names) Tiles.Add(new GameTile(n));
        _grid = FocusGrid.Columns(names.Count, Cols, wrap: false);
        _grid.Index = Math.Max(0, names.ToList().IndexOf(current));
        Status = names.Count == 0 ? "The host shares no apps" : "";
        Busy = false;
        Mark();
    }

    /// <summary>Forgets the host and its list.</summary>
    public void Clear()
    {
        Tiles.Clear();
        _grid = FocusGrid.Columns(0, Cols, wrap: false);
        Host = "";
        Status = "";
        Busy = false;
        Mark();
    }

    public void Fail(string status)
    {
        Tiles.Clear();
        _grid = FocusGrid.Columns(0, Cols, wrap: false);
        Status = status;
        Busy = false;
        Mark();
    }

    /// <summary>Returns false at an edge, where a parent screen can take focus.</summary>
    public bool Move(Nav nav)
    {
        if (!_grid.Move(nav)) return false;
        Mark();
        return true;
    }

    void Mark()
    {
        for (int i = 0; i < Tiles.Count; i++) Tiles[i].IsSelected = i == _grid.Index;
        Raise(nameof(Index));
        Raise(nameof(Selected));
    }
}

/// <summary>
/// The home page: a row of host tiles. Picking one opens that host's apps on a screen of its own. With no host saved the row
/// is one Add host tile.
/// </summary>
public sealed class HomeModel : Observable
{
    FocusGrid _grid = FocusGrid.Columns(0, 1, wrap: false);

    /// <summary>The key of the Add host tile. A host name cannot start with a plus sign.</summary>
    public const string AddKey = "+add-host";

    public ObservableCollection<GameTile> Hosts { get; } = [];
    public int Index => _grid.Index;
    public GameTile? Selected => Hosts.Count == 0 ? null : Hosts[_grid.Index];
    /// <summary>The Add host tile has the focus.</summary>
    public bool IsAddTile => Selected?.Key == AddKey;

    /// <summary>Fills the host row with the selection on <paramref name="current"/> when it is listed.</summary>
    public void Show(IReadOnlyList<HostEntry> hosts, string current)
    {
        Hosts.Clear();
        foreach (var h in hosts) Hosts.Add(new GameTile(h.Title, h.Detail, h.Name));
        if (Hosts.Count == 0) Hosts.Add(new GameTile("Add host", "Find your gaming PC or type its address", AddKey));
        _grid = FocusGrid.Columns(Hosts.Count, Math.Max(1, Hosts.Count), wrap: false);
        _grid.Index = Math.Max(0, hosts.ToList().FindIndex(h => h.Is(current)));
        Mark();
    }

    /// <summary>Returns false at the ends of the row.</summary>
    public bool Move(Nav nav)
    {
        if (!_grid.Move(nav)) return false;
        Mark();
        return true;
    }

    void Mark()
    {
        for (int i = 0; i < Hosts.Count; i++) Hosts[i].IsSelected = i == _grid.Index;
        Raise(nameof(Index));
        Raise(nameof(Selected));
    }
}

public enum HostMenuMode { Menu, Edit, Delete, AddChoice, AddFind }

/// <summary>
/// The card a long press on a host tile opens: the host's actions, the edit rows (name and address) and the delete warning
/// with its countdown.
/// </summary>
public sealed class HostMenuModel : Observable
{
    /// <summary>Seconds the Delete button stays disabled.</summary>
    public const int DeleteSeconds = 5;

    HostMenuMode _mode;
    int _index, _seconds;
    bool _canPair;
    string _title = "", _message = "";

    public HostEntry Host { get; private set; } = new("");
    public ObservableCollection<MenuItem> Items { get; } = [];
    public HostMenuMode Mode { get => _mode; private set => Set(ref _mode, value); }
    public string Title { get => _title; private set => Set(ref _title, value); }
    public string Message { get => _message; private set => Set(ref _message, value); }
    public int Index => _index;
    public MenuItem Selected => Items[_index];
    public int Seconds => _seconds;
    /// <summary>One of the Add host screens: the choice, or the hosts auto find listed.</summary>
    public bool IsAdd => _mode is HostMenuMode.AddChoice or HostMenuMode.AddFind;
    /// <summary>The delete warning is up and its countdown has run out.</summary>
    public bool DeleteReady => _mode == HostMenuMode.Delete && _seconds == 0;

    /// <summary><paramref name="canPair"/> adds Pair, for a client that pairs through StreamerDeck.</summary>
    public void Open(HostEntry host, bool canPair = false)
    {
        Host = host;
        _canPair = canPair;
        ShowMenu();
    }

    /// <summary>Takes a changed host (a new name or address) without leaving the screen.</summary>
    public void Update(HostEntry host) => Host = host;

    public void ShowMenu()
    {
        Mode = HostMenuMode.Menu;
        Title = Host.Title;
        Message = Host.Detail;
        var items = new List<MenuItem>
        {
            new(ItemId.HostConnect, "\uE768", "Connect", "Opens this host.", "Connect"),
            new(ItemId.HostEdit, "\uE70F", "Edit machine", "Changes the name or address.", "Edit"),
        };
        if (_canPair) items.Add(new(ItemId.HostPair, "\uE71B", "Pair", "Pairs this PC with the host using a PIN.", "Pair"));
        items.Add(new(ItemId.HostDelete, "\uE74D", "Delete", "Removes the host.", "Delete", danger: true));
        Fill([.. items]);
    }

    /// <summary>The choice of how to add a host, on a screen of its own.</summary>
    public void ShowAddChoice()
    {
        Mode = HostMenuMode.AddChoice;
        Title = "Add host";
        Message = "How do you want to find your gaming PC?";
        Fill(
            new MenuItem(ItemId.AddAuto, "\uE721", "Auto find", "Looks for gaming PCs on your network.", "Find"),
            new MenuItem(ItemId.AddManual, "\uE70F", "Manual", "Type the address of the gaming PC.", "Type"));
    }

    /// <summary>
    /// The result of auto find: the hosts found, then Search again and Manual. Null while the search runs, when only Manual is offered.
    /// </summary>
    public void ShowFind(IReadOnlyList<FoundHost>? found)
    {
        Mode = HostMenuMode.AddFind;
        Title = "Auto find";
        var items = new List<MenuItem>();
        if (found == null) Message = "Searching your network";
        else
        {
            Message = found.Count > 0 ? "Pick your gaming PC." : "No gaming PC answered. Check that it is on, on this network, and that Apollo or Sunshine is running.";
            foreach (var f in found) items.Add(new(ItemId.AddFound, "\uE839", f.Name, "Pairs this PC with the gaming PC. A PIN is shown to enter on it.", "Pair") { Value = f.Address });
            items.Add(new(ItemId.AddRescan, "\uE72C", "Search again", "Looks for gaming PCs on your network again.", "Search"));
        }
        items.Add(new(ItemId.AddManual, "\uE70F", "Manual", "Type the address of the gaming PC.", "Type"));
        Fill([.. items]);
    }

    /// <summary>The name and address rows. <paramref name="addressEditable"/> is false for a host whose address the client keeps.</summary>
    public void ShowEdit(bool addressEditable, int index = 0)
    {
        Mode = HostMenuMode.Edit;
        Title = "Edit machine";
        Message = addressEditable ? Host.Name : $"{Host.Name}. Moonlight keeps this address.";
        Fill(
            new MenuItem(ItemId.HostName, "\uE8AC", "Name", "The name shown on the tile.", "Edit") { Value = Host.Title },
            new MenuItem(ItemId.HostAddress, "\uE839", "Address", "The address the host is reached at.", addressEditable ? "Edit" : "") { Value = addressEditable ? Host.Name : Host.Detail.Length > 0 ? Host.Detail : Host.Name });
        Select(index);
    }

    /// <summary>The warning. Cancel has the focus and Delete stays disabled for <see cref="DeleteSeconds"/> seconds.</summary>
    public void ShowDelete()
    {
        Mode = HostMenuMode.Delete;
        _seconds = DeleteSeconds;
        Title = $"Delete {Host.Title}?";
        Message = _canPair
            ? "Removes the host from StreamerDeck and Moonlight. Moonlight is closed first if it is running. The host still lists this PC as paired."
            : "Removes the host from StreamerDeck.";
        Fill(
            new MenuItem(ItemId.HostCancel, "\uE711", "Cancel", "Keeps the host.", "Cancel"),
            new MenuItem(ItemId.HostDeleteNow, "\uE74D", "Delete", "Removes the host.", "Delete", danger: true) { Value = _seconds.ToString() });
        Raise(nameof(Seconds));
        Raise(nameof(DeleteReady));
    }

    /// <summary>One second of the countdown. False once it is over (or when no warning is up).</summary>
    public bool Tick()
    {
        if (_mode != HostMenuMode.Delete || _seconds == 0) return false;
        _seconds--;
        Items[1].Value = _seconds > 0 ? _seconds.ToString() : "";
        Raise(nameof(Seconds));
        Raise(nameof(DeleteReady));
        return _seconds > 0;
    }

    /// <summary>Up and down wrap round the list.</summary>
    public void Move(int delta) => Select((_index + delta + Items.Count) % Items.Count);

    void Fill(params MenuItem[] items)
    {
        Items.Clear();
        foreach (var i in items) Items.Add(i);
        Select(0);
    }

    void Select(int i)
    {
        _index = i;
        for (int n = 0; n < Items.Count; n++) Items[n].IsSelected = n == i;
        Raise(nameof(Index));
        Raise(nameof(Selected));
    }
}

public sealed class OverlayModel : Observable
{
    public Legend Legend { get; } = new();

    /// <summary>Tab indexes. The first two are the tab row, left to right; the power button above it is not in <see cref="Tabs"/>.</summary>
    public const int SettingsTab = 0, HomeTab = 1, PowerTab = 2;

    public ObservableCollection<TabItem> Tabs { get; } = [new("Settings"), new("Home")];

    /// <summary>The breadcrumb of the screens on the stack that have a title. Empty titles (keyboard, power) are not shown.</summary>
    public ObservableCollection<CrumbItem> Crumbs { get; } = [];

    /// <summary>The choices of the power page.</summary>
    public ObservableCollection<MenuItem> PowerItems { get; } =
    [
        new(ItemId.ExitApp, "\uE711", "Exit app", "Ends the stream, closes the app on the host if that setting is on, and closes StreamerDeck.", "Exit", confirm: true, danger: true),
        new(ItemId.ShutdownPc, "\uE7E8", "Shut down this PC", "Ends the stream and shuts this PC down.", "Shut down", confirm: true, danger: true),
    ];

    public Chip HostChip { get; } = new("Host");
    public Chip PadChip { get; } = new("Controller");

    public ObservableCollection<HealthRow> HealthRows { get; } = [];
    public SettingsModel Settings { get; } = new();
    public OskModel Osk { get; } = new();
    public ColourPickModel Picker { get; } = new();
    /// <summary>The colour picker popup is up. It hides while the on screen keyboard types its hex code.</summary>
    public bool ShowPicker => Picker.IsOpen && !IsKeyboard;
    public PairModel Pair { get; } = new();
    public AddedModel Added { get; } = new();
    public GamesModel Games { get; } = new();
    public HomeModel Home { get; } = new();
    public HostMenuModel HostMenu { get; } = new();

    // The screens, root first. Home and Settings are roots; everything else is pushed on top of one.
    readonly List<(string Id, string Title)> _stack = [("home", "Home")];
    int _powerIndex, _tabIndex, _crumbIndex;
    bool _tabsFocused, _crumbsFocused;
    string _clock = "", _date = "", _toast = "", _healthSummary = "", _subtitle = Environment.MachineName;
    bool _toastVisible, _healthBusy;

    static string TitleOf(string id) => id switch { "home" => "Home", "settings" => "Settings", "health" => "Health", "apps" => "Apps", "pair" => "Pair host", _ => "" };

    /// <summary>The screen on top of the stack. Setting it makes that screen the only one (a top level page, or a lone screen in tests and demos).</summary>
    public string Page
    {
        get => _stack[^1].Id;
        set => Reset(value);
    }

    public int Depth => _stack.Count;

    /// <summary>Makes <paramref name="id"/> the only screen: a top level page.</summary>
    public void Reset(string id)
    {
        _stack.Clear();
        _stack.Add((id, TitleOf(id)));
        Changed();
    }

    /// <summary>Shows a screen over the current one. An empty title keeps it out of the breadcrumb.</summary>
    public void Push(string id, string title = "")
    {
        _stack.Add((id, title));
        Changed();
    }

    /// <summary>Goes up one screen. The root stays.</summary>
    public void Pop()
    {
        if (_stack.Count < 2) return;
        _stack.RemoveAt(_stack.Count - 1);
        Changed();
    }

    /// <summary>Replaces the title of the screen on top (the apps screen shows the host's name).</summary>
    public void Retitle(string title)
    {
        _stack[^1] = (_stack[^1].Id, title);
        Changed();
    }

    void Changed()
    {
        _tabsFocused = false;
        _crumbsFocused = false;
        Crumbs.Clear();
        foreach (var (_, title) in _stack) if (title.Length > 0) Crumbs.Add(new CrumbItem(title));
        _crumbIndex = Math.Max(0, Crumbs.Count - 1);
        UpdateTabs();
        UpdateCrumbs();
        Raise(nameof(Page));
        Raise(nameof(Depth));
        Raise(nameof(IsPower)); Raise(nameof(IsHostMenu)); Raise(nameof(ShowTabs)); Raise(nameof(ShowCrumbs)); Raise(nameof(IsHealth)); Raise(nameof(IsAbout)); Raise(nameof(IsSettings)); Raise(nameof(IsKeyboard)); Raise(nameof(ShowPicker));
        Raise(nameof(IsArea)); Raise(nameof(ShowSettings)); Raise(nameof(IsPair)); Raise(nameof(IsAdded)); Raise(nameof(IsApps)); Raise(nameof(IsHome)); Raise(nameof(BackHint)); Raise(nameof(BackKey));
    }

    public bool IsHealth => Page == "health";
    public bool IsAbout => Page == "about";
    /// <summary>The About page: the version of this build. The rest of the page is fixed text.</summary>
    public string AppVersion { get; } = "Version " + (typeof(OverlayModel).Assembly.GetName().Version?.ToString(3) ?? "?");
    public bool IsSettings => Page == "settings";
    /// <summary>A sub menu of Settings (Streaming, App and so on), opened from the Settings page.</summary>
    public bool IsArea => Page == "area";
    /// <summary>Both show the settings list: the page of sub menus and the rows of one sub menu.</summary>
    public bool ShowSettings => IsSettings || IsArea;
    public bool IsKeyboard => Page == "keyboard";
    public bool IsPair => Page == "pair";
    /// <summary>The end screen of Add host on a new install (untitled).</summary>
    public bool IsAdded => Page == "added";
    /// <summary>A host's apps, opened from the home page.</summary>
    public bool IsApps => Page == "apps";
    public bool IsHome => Page == "home";
    public bool IsPower => Page == "power";
    /// <summary>The card of a host tile's long press (untitled, so no breadcrumb).</summary>
    public bool IsHostMenu => Page == "hostmenu";
    /// <summary>The tab bar belongs to the two top level pages.</summary>
    public bool ShowTabs => IsHome || IsSettings;
    /// <summary>A screen below the top level with a title shows the breadcrumb where the tabs are.</summary>
    public bool ShowCrumbs => _stack.Count > 1 && _stack[^1].Title.Length > 0;
    /// <summary>The tab bar (and not the page below it) takes the arrow keys.</summary>
    public bool TabsFocused => _tabsFocused;
    /// <summary>The page below the tab bar owns the selection; while the tab bar has the focus the selection is not drawn.</summary>
    public bool ContentFocused => !_tabsFocused;
    /// <summary>The breadcrumb takes the arrow keys.</summary>
    public bool CrumbsFocused => _crumbsFocused;
    /// <summary>The crumb under the focus; the last one is the screen on show.</summary>
    public int CrumbIndex => _crumbIndex;
    /// <summary><see cref="SettingsTab"/>, <see cref="HomeTab"/> or <see cref="PowerTab"/>.</summary>
    public int TabIndex => _tabIndex;
    public bool PowerFocused => _tabsFocused && _tabIndex == PowerTab;

    public int PowerIndex
    {
        get => _powerIndex;
        set
        {
            value = Math.Clamp(value, 0, PowerItems.Count - 1);
            foreach (var i in PowerItems) { i.IsSelected = false; i.IsArmed = false; }
            PowerItems[value].IsSelected = true;
            Set(ref _powerIndex, value);
            Raise(nameof(PowerSelected));
        }
    }

    public MenuItem PowerSelected => PowerItems[_powerIndex];

    /// <summary>Gives the tab bar the focus, on <paramref name="index"/> or on the tab of the page shown.</summary>
    public void FocusTabs(int? index = null)
    {
        _crumbsFocused = false;
        _tabsFocused = true;
        _tabIndex = index ?? (IsSettings ? SettingsTab : HomeTab);
        UpdateTabs();
        UpdateCrumbs();
    }

    /// <summary>Gives the breadcrumb the focus, on the screen on show. Does nothing without a breadcrumb.</summary>
    public void FocusCrumbs()
    {
        if (!ShowCrumbs) return;
        _tabsFocused = false;
        _crumbsFocused = true;
        _crumbIndex = Crumbs.Count - 1;
        UpdateTabs();
        UpdateCrumbs();
    }

    /// <summary>Moves along the breadcrumb, stopping at the ends.</summary>
    public void MoveCrumb(int delta)
    {
        if (!_crumbsFocused) return;
        _crumbIndex = Math.Clamp(_crumbIndex + delta, 0, Crumbs.Count - 1);
        UpdateCrumbs();
    }

    public void FocusContent()
    {
        _tabsFocused = false;
        _crumbsFocused = false;
        UpdateTabs();
        UpdateCrumbs();
    }

    void UpdateTabs()
    {
        Tabs[SettingsTab].IsActive = IsSettings;
        Tabs[HomeTab].IsActive = IsHome;
        for (int i = 0; i < Tabs.Count; i++) Tabs[i].IsFocused = _tabsFocused && _tabIndex == i;
        Raise(nameof(TabsFocused));
        Raise(nameof(ContentFocused));
        Raise(nameof(TabIndex));
        Raise(nameof(PowerFocused));
    }

    void UpdateCrumbs()
    {
        for (int i = 0; i < Crumbs.Count; i++)
        {
            Crumbs[i].IsCurrent = i == Crumbs.Count - 1;
            Crumbs[i].IsFocused = _crumbsFocused && i == _crumbIndex;
        }
        Raise(nameof(CrumbsFocused));
        Raise(nameof(CrumbIndex));
    }

    /// <summary>What B does in the hint bar: on the keyboard it deletes, while pairing it cancels.</summary>
    /// <summary>The button token of B in the hint bar: on the keyboard it is the key that deletes.</summary>
    public string BackKey => IsKeyboard ? "{Back}" : "{B}";
    public string BackHint => IsKeyboard ? "Delete" : IsPair && Pair.Busy ? "Cancel" : "Back";
    public string Clock { get => _clock; set => Set(ref _clock, value); }
    public string Date { get => _date; set => Set(ref _date, value); }
    public string Subtitle { get => _subtitle; set => Set(ref _subtitle, value); }
    public string Toast { get => _toast; set => Set(ref _toast, value); }
    public bool ToastVisible { get => _toastVisible; set => Set(ref _toastVisible, value); }
    public bool HealthBusy { get => _healthBusy; set => Set(ref _healthBusy, value); }
    public string HealthSummary { get => _healthSummary; set => Set(ref _healthSummary, value); }

    public OverlayModel()
    {
        Pair.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(PairModel.Busy)) Raise(nameof(BackHint)); };
        Picker.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(ColourPickModel.IsOpen)) Raise(nameof(ShowPicker)); };
        Reset("home");
        PowerIndex = 0;
    }
}
