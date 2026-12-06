using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using StreamerDeck.App.Input;

namespace StreamerDeck.App.Overlay;

/// <summary>Colour maths for the picker and the Custom scheme. Hue is in degrees, saturation and value from 0 to 1.</summary>
public static class Hsv
{
    public static Color ToColor(double h, double s, double v)
    {
        h = (h % 360 + 360) % 360;
        s = Math.Clamp(s, 0, 1);
        v = Math.Clamp(v, 0, 1);
        var c = v * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = v - c;
        var (r, g, b) = (int)(h / 60) switch
        {
            0 => (c, x, 0.0), 1 => (x, c, 0.0), 2 => (0.0, c, x),
            3 => (0.0, x, c), 4 => (x, 0.0, c), _ => (c, 0.0, x),
        };
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    public static (double H, double S, double V) From(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var d = max - Math.Min(r, Math.Min(g, b));
        var h = d == 0 ? 0 : max == r ? 60 * ((g - b) / d % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
        return ((h + 360) % 360, max == 0 ? 0 : d / max, max);
    }

    /// <summary>RRGGBB with or without a leading #, or the short RGB form.</summary>
    public static bool TryParseHex(string? text, out Color colour)
    {
        colour = default;
        var t = (text ?? "").Trim().TrimStart('#');
        if (t.Length == 3) t = string.Concat(t.Select(ch => new string(ch, 2)));
        if (t.Length != 6 || !t.All(Uri.IsHexDigit)) return false;
        colour = Color.FromRgb(Convert.ToByte(t[..2], 16), Convert.ToByte(t[2..4], 16), Convert.ToByte(t[4..], 16));
        return true;
    }

    public static string Hex(Color c) => $"{c.R:X2}{c.G:X2}{c.B:X2}";

    public static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));
}

public enum PickFocus { Wheel, Hex, Save }
public enum PickResult { None, Edit, Save, Cancel }

/// <summary>
/// The colour picker popup: a hue and saturation disc, a brightness step, a hex code and a Save button. The left stick moves the
/// cursor over the disc, as does the mouse by clicking or dragging, Left and Right change the brightness, Up and Down move between the disc, the hex code and Save.
/// </summary>
public sealed class ColourPickModel : Observable
{
    /// <summary>Brightness step of Left and Right, as a fraction.</summary>
    public const double BrightnessStep = 0.05;
    const double Dead = 0.2, Speed = 1.4;

    bool _open;
    string _title = "", _note = "";
    double _h, _s, _v = 1, _px, _py;
    Color _colour = Colors.White;
    PickFocus _focus;

    public bool IsOpen { get => _open; private set => Set(ref _open, value); }
    public string Title { get => _title; private set => Set(ref _title, value); }
    /// <summary>A short message under the hex code, for a code that is not a colour.</summary>
    public string Note { get => _note; set => Set(ref _note, value); }
    public PickFocus Focus
    {
        get => _focus;
        private set
        {
            if (!Set(ref _focus, value)) return;
            Raise(nameof(WheelFocused)); Raise(nameof(HexFocused)); Raise(nameof(SaveFocused)); Raise(nameof(Hint));
        }
    }

    public bool WheelFocused => Focus == PickFocus.Wheel;
    public bool HexFocused => Focus == PickFocus.Hex;
    public bool SaveFocused => Focus == PickFocus.Save;

    public double Hue => _h;
    public double Sat => _s;
    public double Val => _v;
    /// <summary>The cursor on the disc, from minus 1 to 1 on each side, y down.</summary>
    public double Px => _px;
    public double Py => _py;

    public Color Colour => _colour;
    public string HexDigits => Hsv.Hex(_colour);
    public string Hex => "#" + HexDigits;
    public Brush Swatch { get; private set; } = Brushes.White;
    public string BrightnessText => $"Brightness {Math.Round(_v * 100)}%";

    public string Hint => Focus switch
    {
        PickFocus.Wheel => "Left stick or mouse picks a colour. Left, Right or scroll changes the brightness. {B} Cancel",
        PickFocus.Hex => "{A} Type a hex code. {B} Cancel",
        _ => "{A} Save. {B} Cancel",
    };

    public void Open(string title, Color colour)
    {
        Title = title;
        Note = "";
        Take(colour);
        Focus = PickFocus.Wheel;
        IsOpen = true;
    }

    public void Close() => IsOpen = false;

    /// <summary>Takes a colour as the current one; also places the cursor.</summary>
    void Take(Color c)
    {
        (_h, _s, _v) = Hsv.From(c);
        _px = _s * Math.Cos(_h * Math.PI / 180);
        _py = -_s * Math.Sin(_h * Math.PI / 180);
        _colour = c;
        Refresh();
    }

    /// <summary>The colour from the hue, saturation and brightness after a move.</summary>
    void FromHsv()
    {
        _colour = Hsv.ToColor(_h, _s, _v);
        Refresh();
    }

    void Refresh()
    {
        var b = new SolidColorBrush(_colour);
        b.Freeze();
        Swatch = b;
        Raise(nameof(Swatch)); Raise(nameof(Colour)); Raise(nameof(Hex)); Raise(nameof(HexDigits)); Raise(nameof(BrightnessText));
        Raise(nameof(Px)); Raise(nameof(Py)); Raise(nameof(Hue)); Raise(nameof(Sat)); Raise(nameof(Val));
    }

    /// <summary>Takes a typed hex code. False, with a note, when it is not a colour.</summary>
    public bool SetHex(string text)
    {
        if (!Hsv.TryParseHex(text, out var c))
        {
            Note = "That is not a colour. Use six digits from 0 to 9 and A to F.";
            return false;
        }
        Note = "";
        Take(c);
        return true;
    }

    /// <summary>
    /// Moves the cursor with the left stick for one tick of <paramref name="dt"/> seconds. Small deflections move slowly so a
    /// colour can be placed exactly. True when the cursor moved.
    /// </summary>
    public bool Stick(double x, double y, double dt)
    {
        if (!IsOpen) return false;
        var m = Math.Sqrt(x * x + y * y);
        if (m < Dead) return false;
        var f = Math.Min(1, (m - Dead) / (1 - Dead));
        var step = Speed * Math.Pow(f, 1.5) * dt / m;
        var nx = _px + x * step;
        var ny = _py - y * step;
        var r = Math.Sqrt(nx * nx + ny * ny);
        return Place(nx, ny);
    }

    /// <summary>
    /// Puts the cursor at a point of the disc, from minus 1 to 1 on each side with y down; a point outside lands on the rim.
    /// True when the cursor moved.
    /// </summary>
    public bool Place(double nx, double ny)
    {
        if (!IsOpen) return false;
        var r = Math.Sqrt(nx * nx + ny * ny);
        if (r > 1) { nx /= r; ny /= r; r = 1; }
        if (nx == _px && ny == _py) return false;
        _px = nx;
        _py = ny;
        _s = r;
        if (r > 1e-6) _h = (Math.Atan2(-ny, nx) * 180 / Math.PI + 360) % 360;
        Note = "";
        FromHsv();
        return true;
    }

    /// <summary>Changes the brightness by whole steps. False at either end.</summary>
    public bool Brighten(int steps)
    {
        var n = Math.Clamp(Math.Round((_v + steps * BrightnessStep) / BrightnessStep) * BrightnessStep, 0, 1);
        if (Math.Abs(n - _v) < 1e-9) return false;
        _v = n;
        Note = "";
        FromHsv();
        return true;
    }

    /// <summary>Moves the focus straight to a part, for a click.</summary>
    public void FocusOn(PickFocus part) => Focus = part;

    public PickResult Handle(Cmd cmd)
    {
        switch (cmd)
        {
            case Cmd.Up: if (Focus > PickFocus.Wheel) Focus--; break;
            case Cmd.Down: if (Focus < PickFocus.Save) Focus++; break;
            case Cmd.Left: if (Focus == PickFocus.Wheel) Brighten(-1); break;
            case Cmd.Right: if (Focus == PickFocus.Wheel) Brighten(1); break;
            case Cmd.Select:
                if (Focus == PickFocus.Hex) return PickResult.Edit;
                if (Focus == PickFocus.Save) return PickResult.Save;
                break;
            case Cmd.Back: return PickResult.Cancel;
        }
        return PickResult.None;
    }

    /// <summary>The command ran into the end of what it moves: the first or last element, or the brightness limit.</summary>
    public bool AtEnd(Cmd cmd) => cmd switch
    {
        Cmd.Up => Focus == PickFocus.Wheel,
        Cmd.Down => Focus == PickFocus.Save,
        Cmd.Left or Cmd.Right => Focus == PickFocus.Wheel,
        _ => false,
    };
}

/// <summary>The disc of the colour picker with its cursor, drawn from a <see cref="ColourPickModel"/>.</summary>
public sealed class ColourWheel : FrameworkElement
{
    const int Px = 400;
    static readonly Lazy<BitmapSource> Disc = new(BuildDisc);
    ColourPickModel? _m;

    /// <summary>The mouse moved the cursor or changed the brightness.</summary>
    public event Action? Used;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var (x, y) = At(e);
        // The corners of the square around the disc do nothing; a click just off the rim still counts.
        if (_m == null || Math.Sqrt(x * x + y * y) > 1.08) return;
        e.Handled = true;
        CaptureMouse();
        _m.FocusOn(PickFocus.Wheel);
        _m.Place(x, y);
        Used?.Invoke();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_m == null || !IsMouseCaptured) return;
        var (x, y) = At(e);
        if (_m.Place(x, y)) Used?.Invoke();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (_m == null) return;
        e.Handled = true;
        if (_m.Brighten(Math.Sign(e.Delta))) Used?.Invoke();
    }

    (double X, double Y) At(MouseEventArgs e)
    {
        var rad = Math.Min(ActualWidth, ActualHeight) / 2;
        var p = e.GetPosition(this);
        return ((p.X - ActualWidth / 2) / rad, (p.Y - ActualHeight / 2) / rad);
    }

    public void Attach(ColourPickModel m)
    {
        _m = m;
        m.PropertyChanged += (_, _) => InvalidateVisual();
    }

    static BitmapSource BuildDisc()
    {
        var bmp = new WriteableBitmap(Px, Px, 96, 96, PixelFormats.Pbgra32, null);
        var buf = new byte[Px * Px * 4];
        var c = (Px - 1) / 2.0;
        for (var y = 0; y < Px; y++)
            for (var x = 0; x < Px; x++)
            {
                double dx = (x - c) / c, dy = (y - c) / c;
                var r = Math.Sqrt(dx * dx + dy * dy);
                if (r > 1.01) continue;
                var a = Math.Clamp((1.01 - r) * c, 0, 1);
                var col = Hsv.ToColor(Math.Atan2(-dy, dx) * 180 / Math.PI, Math.Min(1, r), 1);
                var i = (y * Px + x) * 4;
                buf[i] = (byte)(col.B * a);
                buf[i + 1] = (byte)(col.G * a);
                buf[i + 2] = (byte)(col.R * a);
                buf[i + 3] = (byte)(255 * a);
            }
        bmp.WritePixels(new Int32Rect(0, 0, Px, Px), buf, Px * 4, 0);
        bmp.Freeze();
        return bmp;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0) return;
        var rad = size / 2;
        var mid = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawImage(Disc.Value, new Rect(mid.X - rad, mid.Y - rad, size, size));
        if (_m == null) return;
        var dark = Brushes.Black.Clone();
        dark.Opacity = 1 - _m.Val;
        dc.DrawEllipse(dark, null, mid, rad, rad);
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(0x55, 255, 255, 255)), 2), mid, rad, rad);
        var at = new Point(mid.X + _m.Px * rad, mid.Y + _m.Py * rad);
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(0xAA, 0, 0, 0)), 9), at, 17, 17);
        dc.DrawEllipse(new SolidColorBrush(_m.Colour), new Pen(Brushes.White, 4), at, 15, 15);
    }
}
