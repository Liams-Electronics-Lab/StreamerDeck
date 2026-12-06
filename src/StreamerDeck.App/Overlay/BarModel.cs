using System.Collections.ObjectModel;

namespace StreamerDeck.App.Overlay;

public enum BarId { Mouse, Keyboard, Guide, Stats, Power }

/// <summary>One button of the in-stream bar. Guide has no glyph: the bar draws its picture.</summary>
public sealed class BarItem(BarId id, string glyph, string caption) : Observable
{
    bool _selected, _on;
    public BarId Id { get; } = id;
    public string Glyph { get; } = glyph;
    public string Caption { get; } = caption;
    public bool IsGuide => Id == BarId.Guide;
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }
    /// <summary>A switch that is on (Moonlight's mouse mode).</summary>
    public bool IsOn { get => _on; set => Set(ref _on, value); }
}

/// <summary>
/// The bar shown over a running stream: Mouse mode, On screen keyboard, Guide in the middle, Stream stats and Power.
/// Power opens a popup with Exit stream, Shut down host and Sleep host.
/// </summary>
public sealed class BarModel : Observable
{
    public Legend Legend { get; } = new();

    public ObservableCollection<BarItem> Items { get; } =
    [
        new(BarId.Mouse, "\uE962", "Mouse mode"),
        new(BarId.Keyboard, "\uE765", "On screen keyboard"),
        new(BarId.Guide, "", "Guide button"),
        new(BarId.Stats, "\uE9D9", "Stream stats"),
        new(BarId.Power, "\uE7E8", "Power"),
    ];

    public ObservableCollection<MenuItem> PowerItems { get; } =
    [
        new(ItemId.ExitStream, "\uE711", "Exit stream", "Ends the stream and goes back to the home screen.", "Exit", confirm: true, danger: true),
        new(ItemId.ShutdownHost, "\uE7E8", "Shut down host", "Shuts the host PC down over SSH.", "Shut down", confirm: true, danger: true),
        new(ItemId.SleepHost, "\uE708", "Sleep host", "Puts the host PC to sleep over SSH.", "Sleep", confirm: true, danger: true),
    ];

    /// <summary>The rows of the keyboard options popup. Keys are those of <see cref="AgentSettings"/>.</summary>
    public IReadOnlyList<SettingItem> KeyboardOptions { get; } =
    [
        SettingItem.Choice("kb-size", "", "Size", "", SettingScope.Agent,
            ("60%", "60"), ("70%", "70"), ("85%", "85"), ("100%", "100"), ("115%", "115"), ("130%", "130")),
        SettingItem.Choice("kb-transparency", "", "Transparency", "", SettingScope.Agent,
            ("Off", "0"), ("15%", "15"), ("30%", "30"), ("45%", "45"), ("60%", "60")),
        SettingItem.OnOff("kb-close-on-enter", "", "Close on Enter", "", SettingScope.Agent),
        SettingItem.OnOff("kb-quick-open", "", "Hold Y + Back to open", "", SettingScope.Agent),
    ];

    /// <summary>The keyboard page, shown in place of the buttons' caption while <see cref="KeyboardOpen"/>.</summary>
    public HostKeyModel Keys { get; } = new();

    int _index, _powerIndex, _optionIndex;
    bool _powerOpen, _keyboardOpen, _menuOpen, _optionsOpen, _taskManager = true;
    string _note = "", _optionsTitle = "";
    IReadOnlyList<SettingItem> _optionRows = [];
    double _keyScale = 1, _keyOpacity = 1;

    /// <summary>The selected button has a dropdown on a long press.</summary>
    public bool HasMenu => Selected.Id is BarId.Keyboard or BarId.Guide;

    /// <summary>The dropdown of the selected button is the Options popup (Keyboard), not a single action.</summary>
    public bool HasOptions => Selected.Id is BarId.Keyboard;

    /// <summary>What the dropdown row says. Guide has no options: its row opens Task Manager on the host.</summary>
    public string MenuText => Selected.Id == BarId.Guide ? (_taskManager ? "Task Manager on host" : "Task Manager needs system keys on") : "Options";

    /// <summary>The Guide dropdown can act. False when the settings turn off sending system keys to the host: the row is greyed and does nothing.</summary>
    public bool TaskManagerAvailable
    {
        get => _taskManager;
        set { if (Set(ref _taskManager, value)) { Raise(nameof(MenuText)); Raise(nameof(MenuOpacity)); } }
    }

    public double MenuOpacity => Selected.Id == BarId.Guide && !_taskManager ? 0.45 : 1;
    public string MenuGlyph => Selected.Id == BarId.Guide ? "\uE7C4" : "\uE713";

    /// <summary>The dropdown under the selected button.</summary>
    public bool MenuOpen
    {
        get => _menuOpen;
        set
        {
            if (!Set(ref _menuOpen, value)) return;
            Raise(nameof(MenuOffset));
            Raise(nameof(MenuText));
            Raise(nameof(MenuGlyph));
            Raise(nameof(MenuOpacity));
            Raise(nameof(Caption));
        }
    }

    /// <summary>Distance of the selected button from the middle of the bar on the 1920 wide design, for the dropdown.</summary>
    public double MenuOffset => Selected.Id == BarId.Keyboard ? -158 : 0;

    /// <summary>The options popup of the button the dropdown belongs to.</summary>
    public bool OptionsOpen
    {
        get => _optionsOpen;
        set { if (Set(ref _optionsOpen, value)) Raise(nameof(Caption)); }
    }

    public string OptionsTitle { get => _optionsTitle; private set => Set(ref _optionsTitle, value); }
    public IReadOnlyList<SettingItem> OptionRows { get => _optionRows; private set => Set(ref _optionRows, value); }
    public SettingItem SelectedOption => OptionRows[_optionIndex];

    /// <summary>Replaces the dropdown with the options popup, on its first row.</summary>
    public void OpenOptions()
    {
        if (!HasOptions) return;
        MenuOpen = false;
        OptionsTitle = "Keyboard options";
        OptionRows = KeyboardOptions;
        SelectOption(0);
        OptionsOpen = true;
    }

    /// <summary>Up and down stop at the ends.</summary>
    public void MoveOption(int delta) => SelectOption(Math.Clamp(_optionIndex + delta, 0, OptionRows.Count - 1));

    void SelectOption(int i)
    {
        _optionIndex = i;
        for (int n = 0; n < OptionRows.Count; n++) OptionRows[n].IsSelected = n == i;
        Raise(nameof(SelectedOption));
    }

    /// <summary>Scale of the keyboard, 1 is the designed size.</summary>
    public double KeyScale { get => _keyScale; set => Set(ref _keyScale, value); }
    /// <summary>Opacity of the keyboard, 1 is solid.</summary>
    public double KeyOpacity { get => _keyOpacity; set => Set(ref _keyOpacity, value); }

    public BarItem Selected => Items[_index];
    public MenuItem PowerSelected => PowerItems[_powerIndex];

    public int Index
    {
        get => _index;
        set
        {
            value = Math.Clamp(value, 0, Items.Count - 1);
            foreach (var i in Items) i.IsSelected = false;
            Items[value].IsSelected = true;
            Set(ref _index, value);
            Raise(nameof(Selected));
            Raise(nameof(Caption));
        }
    }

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

    public bool PowerOpen
    {
        get => _powerOpen;
        set
        {
            if (!Set(ref _powerOpen, value)) return;
            if (value) PowerIndex = 0;
            Raise(nameof(Caption));
        }
    }

    public bool KeyboardOpen
    {
        get => _keyboardOpen;
        set
        {
            if (!Set(ref _keyboardOpen, value)) return;
            if (value) Keys.Reset();
            Raise(nameof(Caption));
            Raise(nameof(ShowButtons));
        }
    }

    /// <summary>The row of buttons and its caption. Hidden while the keyboard is open so only the keyboard covers the remote screen.</summary>
    public bool ShowButtons => !_keyboardOpen;

    /// <summary>A short message that replaces the caption (for example when a button cannot act yet).</summary>
    public string Note { get => _note; set { if (Set(ref _note, value)) Raise(nameof(Caption)); } }

    /// <summary>The line under the bar: the note, else the name of the selected button.</summary>
    public string Caption => _powerOpen || _keyboardOpen || _menuOpen || _optionsOpen ? "" : _note.Length > 0 ? _note : Selected.Caption;

    public void Move(int delta) => Index += delta;

    /// <summary>The state each time the bar opens: first button, no popup, no note.</summary>
    public void Reset()
    {
        PowerOpen = false;
        KeyboardOpen = false;
        MenuOpen = false;
        OptionsOpen = false;
        Note = "";
        PowerIndex = 0;
        Index = 0;
    }

    public BarModel() => Index = 0;
}
