using StreamerDeck.App.Input;

namespace StreamerDeck.App.Overlay;

public enum OskKind { Char, Shift, Back, Clear, Space, Done, Cancel }
public enum OskResult { None, Done, Cancel }

public sealed class OskKey(string plain, string shifted, OskKind kind, double units = 1) : Observable
{
    /// <summary>Pitch of one unit of key width on the 1920 by 1080 design.</summary>
    const double Pitch = 84;

    public string Plain { get; } = plain;
    public OskKind Kind { get; } = kind;
    public double Units { get; } = units;
    public double Width => Units * Pitch - 8;

    bool _selected, _on, _shifted;
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }
    /// <summary>The Shift key while shift is on.</summary>
    public bool IsOn { get => _on; set => Set(ref _on, value); }
    public bool ShowShifted { get => _shifted; set { if (Set(ref _shifted, value)) Raise(nameof(Text)); } }
    public string Text => _shifted && Kind == OskKind.Char ? shifted : Plain;
}

/// <summary>US layout keyboard driven by navigation commands: arrows move over the keys, Select presses, Back deletes.</summary>
public sealed class OskModel : Observable
{
    const int ShownMax = 48;

    readonly OskKey[][] _rows;
    readonly FocusGrid _grid;
    readonly OskKey[] _flat;
    string _title = "", _text = "";
    bool _shift;

    public OskKey[][] Rows => _rows;
    /// <summary>0 means no limit.</summary>
    public int MaxLength { get; private set; }
    public string Title { get => _title; private set => Set(ref _title, value); }
    public string Text { get => _text; private set { if (Set(ref _text, value)) Raise(nameof(Shown)); } }
    /// <summary>The end of the text, which is where the caret is, so a long entry still fits the field.</summary>
    public string Shown => _text.Length <= ShownMax ? _text : "…" + _text[^(ShownMax - 1)..];
    public bool Shift
    {
        get => _shift;
        private set
        {
            if (!Set(ref _shift, value)) return;
            foreach (var k in _flat) { k.ShowShifted = value; if (k.Kind == OskKind.Shift) k.IsOn = value; }
        }
    }
    public OskKey Selected => _flat[_grid.Index];

    static OskKey[] Chars(string plain, string shifted) => [.. plain.Select((c, i) => new OskKey(c.ToString(), shifted[i].ToString(), OskKind.Char))];
    static OskKey Fn(string label, OskKind kind, double units) => new(label, label, kind, units);

    public OskModel()
    {
        _rows =
        [
            [.. Chars("`1234567890-=", "~!@#$%^&*()_+"), Fn("Back", OskKind.Back, 2)],
            [.. Chars("qwertyuiop[]\\", "QWERTYUIOP{}|"), Fn("Clear", OskKind.Clear, 2)],
            [.. Chars("asdfghjkl;'", "ASDFGHJKL:\""), Fn("Done", OskKind.Done, 4)],
            [Fn("Shift", OskKind.Shift, 2), .. Chars("zxcvbnm,./", "ZXCVBNM<>?"), Fn("Cancel", OskKind.Cancel, 3)],
            [Fn("Space", OskKind.Space, 15)],
        ];
        _flat = [.. _rows.SelectMany(r => r)];
        _grid = new FocusGrid(_rows.Select(r => r.Select(k => k.Units).ToArray()).ToArray()) { WrapCols = true };
        Open("", "");
    }

    /// <summary>Starts a new entry with focus on Q.</summary>
    public void Open(string title, string text, int maxLength = 0)
    {
        Title = title;
        Text = text;
        MaxLength = maxLength;
        Shift = false;
        _grid.Index = Array.FindIndex(_flat, k => k.Plain == "q");
        ShowSelection();
    }

    void ShowSelection()
    {
        foreach (var k in _flat) k.IsSelected = false;
        Selected.IsSelected = true;
        Raise(nameof(Selected));
    }

    public OskResult Handle(Cmd cmd)
    {
        switch (cmd)
        {
            case Cmd.Select:
                return Press(Selected);
            case Cmd.Back:
                // Back deletes, and leaves the keyboard once there is nothing left to delete.
                if (_text.Length == 0) return OskResult.Cancel;
                Text = _text[..^1];
                return OskResult.None;
            default:
                if (cmd.AsNav() is { } nav && _grid.Move(nav)) ShowSelection();
                return OskResult.None;
        }
    }

    OskResult Press(OskKey key)
    {
        switch (key.Kind)
        {
            case OskKind.Char: Add(key.Text); Shift = false; break;
            case OskKind.Space: Add(" "); break;
            case OskKind.Shift: Shift = !_shift; break;
            case OskKind.Back: if (_text.Length > 0) Text = _text[..^1]; break;
            case OskKind.Clear: Text = ""; break;
            case OskKind.Done: return OskResult.Done;
            case OskKind.Cancel: return OskResult.Cancel;
        }
        return OskResult.None;
    }

    void Add(string s)
    {
        if (MaxLength == 0 || _text.Length < MaxLength) Text = _text + s;
    }
}
