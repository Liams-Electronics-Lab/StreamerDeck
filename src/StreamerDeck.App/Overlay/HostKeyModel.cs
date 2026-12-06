using StreamerDeck.App.Input;

namespace StreamerDeck.App.Overlay;

public enum HostKind { Char, Fn, Shift, Ctrl, Alt, Caps, Close }
public enum HostKeyResult { None, Sent, Close }

/// <summary>A key with the modifiers that were latched when it was pressed.</summary>
public readonly record struct KeyStroke(byte Vk, bool Shift, bool Ctrl, bool Alt);

public sealed class HostKey(string plain, string shifted, byte vk, HostKind kind, double units = 1) : Observable
{
    /// <summary>Pitch of one unit of key width on the 1920 by 1080 design.</summary>
    const double Pitch = 84;

    public string Plain { get; } = plain;
    public byte Vk { get; } = vk;
    public HostKind Kind { get; } = kind;
    public double Width => units * Pitch - 8;

    bool _selected, _on, _shifted;
    /// <summary>A letter key: Caps lock changes it, the digits and symbols follow Shift alone.</summary>
    public bool IsLetter { get; } = kind == HostKind.Char && plain.Length == 1 && char.IsLetter(plain[0]);
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }
    /// <summary>A latched modifier or Caps lock.</summary>
    public bool IsOn { get => _on; set => Set(ref _on, value); }
    public bool ShowShifted { get => _shifted; set { if (Set(ref _shifted, value)) Raise(nameof(Text)); } }
    public string Text => _shifted && Kind == HostKind.Char ? shifted : Plain;
}

/// <summary>
/// US layout keyboard for the in-stream bar. Unlike <see cref="OskModel"/> it holds no text: each key press is a stroke for
/// the host. Shift, Ctrl and Alt latch for one stroke, so Ctrl then C is Ctrl+C. Caps lock stays on until it is pressed
/// again and only changes letters; it is kept here, not read from the host, so what the keys show is what is typed.
/// </summary>
public sealed class HostKeyModel : Observable
{
    readonly HostKey[][] _rows;
    readonly HostKey[] _flat;
    readonly FocusGrid _grid;
    bool _shift, _ctrl, _alt, _caps, _closeOnEnter;

    public HostKey[][] Rows => _rows;
    public HostKey Selected => _flat[_grid.Index];
    /// <summary>The stroke of the last <see cref="HostKeyResult.Sent"/>.</summary>
    public KeyStroke Stroke { get; private set; }

    /// <summary>The Close on Enter setting, shown on the keyboard so it is clear that Enter will close it.</summary>
    public bool CloseOnEnter { get => _closeOnEnter; set => Set(ref _closeOnEnter, value); }

    static byte Vk(char c) => (byte)(c switch
    {
        >= 'a' and <= 'z' => c - 32,
        >= '0' and <= '9' => c,
        '`' => 0xC0, '-' => 0xBD, '=' => 0xBB, '[' => 0xDB, ']' => 0xDD, '\\' => 0xDC,
        ';' => 0xBA, '\'' => 0xDE, ',' => 0xBC, '.' => 0xBE, '/' => 0xBF,
        _ => throw new ArgumentOutOfRangeException(nameof(c)),
    });

    static HostKey[] Chars(string plain, string shifted) => [.. plain.Select((c, i) => new HostKey(c.ToString(), shifted[i].ToString(), Vk(c), HostKind.Char))];
    static HostKey Fn(string label, byte vk, double units) => new(label, label, vk, HostKind.Fn, units);
    static HostKey Mod(string label, HostKind kind, double units) => new(label, label, 0, kind, units);

    public HostKeyModel()
    {
        _rows =
        [
            [Fn("Esc", 0x1B, 1), .. Chars("`1234567890-=", "~!@#$%^&*()_+"), Fn("\u232B", 0x08, 1)],
            [Fn("Tab", 0x09, 2), .. Chars("qwertyuiop[]\\", "QWERTYUIOP{}|")],
            [Mod("Caps", HostKind.Caps, 2), .. Chars("asdfghjkl;'", "ASDFGHJKL:\""), Fn("Enter", 0x0D, 2)],
            [Mod("Shift", HostKind.Shift, 2), .. Chars("zxcvbnm,./", "ZXCVBNM<>?"), Mod("Close", HostKind.Close, 3)],
            [Mod("Ctrl", HostKind.Ctrl, 2), Mod("Alt", HostKind.Alt, 2), Fn("Space", 0x20, 7), Fn("←", 0x25, 1), Fn("↑", 0x26, 1), Fn("↓", 0x28, 1), Fn("→", 0x27, 1)],
        ];
        _flat = [.. _rows.SelectMany(r => r)];
        _grid = new FocusGrid(_rows.Select(r => r.Select(k => k.Width + 8).ToArray()).ToArray()) { WrapCols = true };
        Reset();
    }

    /// <summary>Each time the keyboard opens: nothing latched, Caps lock off, focus on Q.</summary>
    public void Reset()
    {
        _shift = _ctrl = _alt = _caps = false;
        ShowLatches();
        _grid.Index = Array.FindIndex(_flat, k => k.Plain == "q");
        ShowSelection();
    }

    void ShowSelection()
    {
        foreach (var k in _flat) k.IsSelected = false;
        Selected.IsSelected = true;
        Raise(nameof(Selected));
    }

    /// <summary>Caps lock flips the case of letters, but not with Ctrl or Alt held, so Ctrl then C stays Ctrl+C.</summary>
    bool ShiftFor(HostKey k) => k.IsLetter ? _shift ^ (_caps && !_ctrl && !_alt) : _shift;

    void ShowLatches()
    {
        foreach (var k in _flat)
        {
            k.ShowShifted = ShiftFor(k);
            k.IsOn = k.Kind switch { HostKind.Shift => _shift, HostKind.Ctrl => _ctrl, HostKind.Alt => _alt, HostKind.Caps => _caps, _ => false };
        }
    }

    /// <summary>Arrows move over the keys, Select presses, Back leaves the keyboard.</summary>
    public HostKeyResult Handle(Cmd cmd)
    {
        switch (cmd)
        {
            case Cmd.Select: return Press(Selected);
            case Cmd.Back: return HostKeyResult.Close;
            default:
                if (cmd.AsNav() is { } nav && _grid.Move(nav)) ShowSelection();
                return HostKeyResult.None;
        }
    }

    HostKeyResult Press(HostKey key)
    {
        switch (key.Kind)
        {
            case HostKind.Shift: _shift = !_shift; break;
            case HostKind.Ctrl: _ctrl = !_ctrl; break;
            case HostKind.Alt: _alt = !_alt; break;
            case HostKind.Caps: _caps = !_caps; break;
            case HostKind.Close: return HostKeyResult.Close;
            default:
                Stroke = new KeyStroke(key.Vk, ShiftFor(key), _ctrl, _alt);
                _shift = _ctrl = _alt = false;
                ShowLatches();
                return HostKeyResult.Sent;
        }
        ShowLatches();
        return HostKeyResult.None;
    }
}
