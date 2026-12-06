using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace StreamerDeck.App.Overlay;

/// <summary>The colours of the backdrop. Winter is the original look; a colour scheme replaces this one record.</summary>
public sealed record BackdropPalette(Color Base0, Color Base1, Color Base2, Color Glow1, byte Glow1Alpha, Color Glow2, byte Glow2Alpha, Color Accent, Color Pale)
{
    public static readonly BackdropPalette Winter = new(
        Color.FromRgb(0x0A, 0x09, 0x12), Color.FromRgb(0x0D, 0x0B, 0x18), Color.FromRgb(0x07, 0x07, 0x10),
        Color.FromRgb(0x7C, 0x5C, 0xFF), 0x44, Color.FromRgb(0x2B, 0xD4, 0xC4), 0x2A,
        Color.FromRgb(0x88, 0x6A, 0xFF), Color.FromRgb(0xCF, 0xC6, 0xFF));
}

/// <summary>
/// The picture behind the frame: the base gradient and two glows, then for Drift slow light beams with rising dust, for Silk
/// translucent ribbons, for Aurora broad veils of light, or for Facets a shimmering low poly mesh.
/// It is drawn in code so that one palette feeds every style. Static draws the base once and never runs.
/// </summary>
public sealed class BackdropView : FrameworkElement
{
    const double Loop = 16, Tau = Math.PI * 2, FrameGap = 1.0 / 30;
    static readonly double Slant = -28 * Math.PI / 180;

    readonly record struct Beam(double U, double Width, double Strength, int N, double Phase);
    readonly record struct Speck(double X, double Y, double Rise, double Radius, double Alpha, bool Big, double Sway, int SwayN, double SwayPhase, int TwinkleN, double TwinklePhase, int Tint);

    // Position across the slant in screen heights, width, strength, cycles per loop and phase.
    static readonly Beam[] Beams =
    [
        new(0.20, 0.10, 0.50, 1, 0.0), new(0.62, 0.20, 0.35, 1, 2.0), new(1.00, 0.07, 0.45, 2, 4.0),
        new(1.35, 0.16, 0.30, 1, 1.0), new(1.75, 0.09, 0.25, 2, 3.0),
    ];

    static readonly Speck[] Dust = MakeDust();

    // Height, swing and thickness in screen heights, strength, tint, then waves across the screen, cycles per loop and phase
    // of the main wave and of the ripple on it.
    readonly record struct Ribbon(double Y, double Swing, double Thick, double Strength, int Tint, double Waves, int N, double Phase, double Ripple, int RippleN, double RipplePhase);

    static readonly Ribbon[] Ribbons =
    [
        new(0.57, 0.130, 0.150, 0.55, 2, 0.75, 1, 0.0, 1.7, 1, 2.1),
        new(0.65, 0.110, 0.190, 0.85, 0, 0.95, 1, 1.9, 2.1, 2, 0.4),
        new(0.71, 0.085, 0.110, 0.60, 1, 1.25, 2, 3.8, 2.4, 1, 4.6),
        new(0.80, 0.100, 0.230, 0.50, 0, 0.60, 1, 5.1, 1.4, 1, 1.2),
    ];

    const int Steps = 96, Strands = 7;

    // Height and swing in screen heights, fade length above and below, strength, tint, waves across the screen, cycles per
    // loop and phase.
    readonly record struct Veil(double Y, double Swing, double Up, double Down, double Strength, int Tint, double Waves, int N, double Phase);

    static readonly Veil[] Veils =
    [
        new(0.36, 0.10, 0.24, 0.07, 0.42, 0, 0.70, 1, 0.0),
        new(0.58, 0.12, 0.28, 0.08, 0.34, 2, 0.95, 1, 2.3),
        new(0.76, 0.09, 0.20, 0.09, 0.38, 0, 1.30, 2, 4.1),
        new(0.25, 0.07, 0.15, 0.10, 0.15, 1, 1.10, 1, 5.2),
    ];

    // The veils are computed at this size and stretched to the screen, which blurs them at no cost.
    const int VeilW = 240, VeilH = 135;

    readonly record struct Facet(int A, int B, int C, double X, double Y, int Tint, double Tone, int N, double Phase);

    const int MeshCols = 18, MeshRows = 11, Shades = 48;

    // Corners in screen fractions, moved off the grid except along the border.
    static readonly Point[] Corners = MakeCorners();
    static readonly Facet[] Facets = MakeFacets();

    static Point[] MakeCorners()
    {
        var rnd = new Random(11);
        var list = new Point[(MeshCols + 1) * (MeshRows + 1)];
        for (int row = 0; row <= MeshRows; row++)
            for (int col = 0; col <= MeshCols; col++)
            {
                var dx = col == 0 || col == MeshCols ? 0 : rnd.NextDouble() * 0.7 - 0.35;
                var dy = row == 0 || row == MeshRows ? 0 : rnd.NextDouble() * 0.7 - 0.35;
                list[row * (MeshCols + 1) + col] = new Point((col + dx) / MeshCols, (row + dy) / MeshRows);
            }
        return list;
    }

    static Facet[] MakeFacets()
    {
        var rnd = new Random(13);
        var list = new List<Facet>();
        void Add(int a, int b, int c)
        {
            var x = (Corners[a].X + Corners[b].X + Corners[c].X) / 3;
            var y = (Corners[a].Y + Corners[b].Y + Corners[c].Y) / 3;
            // Violet towards the top left, the second glow towards the bottom right, mixed where they meet.
            var tint = (x + y) / 2 + rnd.NextDouble() * 0.3 - 0.15 > 0.66 ? 1 : 0;
            list.Add(new Facet(a, b, c, x, y, tint, rnd.NextDouble(), 1 + rnd.Next(3), rnd.NextDouble() * Tau));
        }
        for (int row = 0; row < MeshRows; row++)
            for (int col = 0; col < MeshCols; col++)
            {
                int tl = row * (MeshCols + 1) + col, tr = tl + 1, bl = tl + MeshCols + 1, br = bl + 1;
                if (rnd.Next(2) == 0) { Add(tl, tr, br); Add(tl, br, bl); }
                else { Add(tl, tr, bl); Add(tr, br, bl); }
            }
        return list.ToArray();
    }

    static Speck[] MakeDust()
    {
        var rnd = new Random(7);
        var list = new Speck[150];
        for (int i = 0; i < list.Length; i++)
        {
            var big = rnd.NextDouble() < 0.07;
            var x = rnd.NextDouble();
            var y = rnd.NextDouble();
            var rise = big || rnd.NextDouble() < 0.65 ? 1 : 2;
            var radius = big ? 26 + rnd.NextDouble() * 20 : 1.1 + rnd.NextDouble() * 2.5;
            var alpha = big ? 0.05 + rnd.NextDouble() * 0.05 : 0.25 + rnd.NextDouble() * 0.65;
            var sway = 0.004 + rnd.NextDouble() * 0.010;
            var swayN = 1 + rnd.Next(2);
            var swayPhase = rnd.NextDouble() * Tau;
            var twinkleN = 1 + rnd.Next(4);
            var twinklePhase = rnd.NextDouble() * Tau;
            var q = rnd.NextDouble();
            list[i] = new Speck(x, y, rise, radius, alpha, big, sway, swayN, swayPhase, twinkleN, twinklePhase, q < 0.55 ? 0 : q < 0.88 ? 1 : 2);
        }
        return list;
    }

    /// <summary>The brushes of one palette, built once and frozen.</summary>
    sealed class Kit
    {
        public readonly Brush Base, Glow1, Glow2, FallY, FallX, Beam;
        public readonly Brush[] Dust, Bokeh, Silk;
        public readonly Pen[] Strand, Edge;
        public readonly Color[] Veil;
        public readonly Brush[][] Shade;
        public readonly Pen Seam;

        public Kit(BackdropPalette p)
        {
            var clear = Color.FromArgb(0, 0, 0, 0);
            Base = Freeze(Linear(Stops((p.Base0, 255, 0), (p.Base1, 255, 0.55), (p.Base2, 255, 1)), new Point(0, 0), new Point(1, 1)));
            Glow1 = Freeze(Radial(0.12, 0.05, 0.75, 0.9, Stops((p.Glow1, p.Glow1Alpha, 0), (clear, 0, 1))));
            Glow2 = Freeze(Radial(0.95, 1.05, 0.6, 0.7, Stops((p.Glow2, p.Glow2Alpha, 0), (clear, 0, 1))));
            // Darkens the beams towards the bottom and the right edge, under the glows.
            FallY = Freeze(Linear(Stops((p.Base1, 0, 0), (p.Base1, 191, 1)), new Point(0, 0), new Point(0, 1)));
            FallX = Freeze(Linear(Stops((p.Base1, 0, 0), (p.Base1, 115, 1)), new Point(0, 0), new Point(1, 0)));
            // A band with the profile of a gaussian, across its width.
            double[] edge = [0, 0.105, 0.37, 0.78, 1];
            var band = new List<(Color, int, double)>();
            for (int i = 0; i < edge.Length; i++) band.Add((p.Accent, (int)Math.Round(255 * edge[i]), i * 0.125));
            for (int i = edge.Length - 2; i >= 0; i--) band.Add((p.Accent, (int)Math.Round(255 * edge[i]), 1 - i * 0.125));
            Beam = Freeze(Linear(Stops(band.ToArray()), new Point(0, 0), new Point(1, 0)));
            Color[] tints = [p.Pale, p.Accent, p.Glow2];
            Dust = tints.Select(c => Freeze(Radial(0.5, 0.5, 0.5, 0.5, Stops((c, 255, 0), (c, 191, 0.25), (c, 71, 0.5), (c, 26, 0.75), (c, 0, 1))))).ToArray();
            Bokeh = tints.Select(c => Freeze(Radial(0.5, 0.5, 0.5, 0.5, Stops((c, 204, 0), (c, 204, 0.55), (c, 102, 0.775), (c, 77, 0.88), (c, 110, 0.95), (c, 0, 1))))).ToArray();
            // One set per ribbon with its strength in the alpha, which avoids an opacity layer for each.
            Color[] silk = [p.Accent, p.Pale, p.Glow2];
            Veil = silk;
            // The facet shades are fixed steps, so a frame creates no brushes. The brightest lean towards the pale tint.
            Shade = new[] { p.Accent, p.Glow2 }.Select(c => Enumerable.Range(0, Shades).Select(i =>
            {
                var f = (double)i / (Shades - 1);
                var pale = 0.7 * f * f * f;
                byte Mix(byte from, byte to) => (byte)Math.Round(from + (to - from) * pale);
                return Freeze(new SolidColorBrush(Color.FromArgb((byte)Math.Round(4 + 112 * f), Mix(c.R, p.Pale.R), Mix(c.G, p.Pale.G), Mix(c.B, p.Pale.B))));
            }).ToArray()).ToArray();
            Seam = Line(p.Pale, 14, 1);
            Silk = Ribbons.Select(r =>
            {
                var c = silk[r.Tint];
                int A(int a) => (int)Math.Round(a * r.Strength);
                return Freeze(Linear(Stops((c, 0, 0), (c, A(78), 0.22), (c, A(30), 0.5), (c, A(92), 0.78), (c, A(14), 1)), new Point(0, 0), new Point(1, 0)));
            }).ToArray();
            Strand = Ribbons.Select(r => Line(silk[r.Tint], 52 * r.Strength, 1)).ToArray();
            Edge = Ribbons.Select(r => Line(p.Pale, 120 * r.Strength, 1.6)).ToArray();
        }

        static GradientStopCollection Stops(params (Color Color, int Alpha, double Offset)[] s)
        {
            var stops = new GradientStopCollection();
            foreach (var (c, a, at) in s) stops.Add(new GradientStop(Color.FromArgb((byte)a, c.R, c.G, c.B), at));
            return stops;
        }

        static LinearGradientBrush Linear(GradientStopCollection stops, Point start, Point end) =>
            new(stops) { StartPoint = start, EndPoint = end };

        static RadialGradientBrush Radial(double cx, double cy, double rx, double ry, GradientStopCollection stops) =>
            new(stops) { Center = new Point(cx, cy), GradientOrigin = new Point(cx, cy), RadiusX = rx, RadiusY = ry };

        static Pen Line(Color c, double alpha, double width)
        {
            var pen = new Pen(Freeze(new SolidColorBrush(Color.FromArgb((byte)Math.Round(alpha), c.R, c.G, c.B))), width);
            pen.Freeze();
            return pen;
        }

        static Brush Freeze(Brush b)
        {
            b.Freeze();
            return b;
        }
    }

    Kit _kit = new(BackdropPalette.Winter);
    WriteableBitmap? _veils;
    byte[] _pixels = [];
    Geometry[] _facets = [];
    Geometry? _seams;
    Size _meshSize;
    string _mode = "drift";
    bool _active, _running;
    double _t, _drawn = -1;
    readonly Stopwatch _clock = new();

    public BackdropView()
    {
        ClipToBounds = true;
        IsHitTestVisible = false;
    }

    /// <summary>The colours in use. A colour scheme sets this.</summary>
    public BackdropPalette Palette
    {
        set
        {
            _kit = new Kit(value);
            InvalidateVisual();
        }
    }

    /// <summary>drift, silk, aurora, facets or static. Anything else draws as static.</summary>
    public string Mode
    {
        get => _mode;
        set
        {
            if (_mode == value) return;
            _mode = value;
            Sync();
            InvalidateVisual();
        }
    }

    /// <summary>True while the animation clock is running.</summary>
    public bool Running => _running;

    /// <summary>Lets the motion run while the frame is on screen. Off stops the clock, so it resumes where it was.</summary>
    public void Run(bool on)
    {
        _active = on;
        Sync();
    }

    /// <summary>Draws one moment of the loop, for the render test.</summary>
    public void Pose(double seconds)
    {
        _t = seconds;
        InvalidateVisual();
    }

    void Sync()
    {
        var run = _active && _mode is "drift" or "silk" or "aurora" or "facets";
        if (run == _running) return;
        _running = run;
        if (run)
        {
            _clock.Start();
            CompositionTarget.Rendering += OnFrame;
        }
        else
        {
            CompositionTarget.Rendering -= OnFrame;
            _clock.Stop();
        }
    }

    void OnFrame(object? sender, EventArgs e)
    {
        var t = _clock.Elapsed.TotalSeconds;
        if (t - _drawn < FrameGap) return;
        _drawn = t;
        _t = t;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 1 || h < 1) return;
        var all = new Rect(0, 0, w, h);
        dc.DrawRectangle(_kit.Base, null, all);
        var drift = _mode == "drift";
        if (drift) DrawBeams(dc, w, h);
        dc.DrawRectangle(_kit.Glow1, null, all);
        dc.DrawRectangle(_kit.Glow2, null, all);
        if (drift) DrawDust(dc, w, h);
        if (_mode == "silk") DrawSilk(dc, w, h);
        if (_mode == "aurora") DrawAurora(dc, w, h);
        if (_mode == "facets") DrawFacets(dc, w, h);
    }

    void DrawBeams(DrawingContext dc, double w, double h)
    {
        var ph = Tau * (_t % Loop) / Loop;
        var n = new Vector(Math.Cos(Slant), Math.Sin(Slant));
        var along = new Vector(-Math.Sin(Slant), Math.Cos(Slant));
        var length = Math.Sqrt(w * w + h * h) * 1.2;
        foreach (var b in Beams)
        {
            var at = n * ((b.U + 0.05 * Math.Sin(b.N * ph + b.Phase)) * h);
            var toMid = (w / 2 - at.X) * along.X + (h / 2 - at.Y) * along.Y;
            var mid = at + along * toMid;
            var m = Matrix.Identity;
            m.Rotate(-28);
            m.Translate(mid.X, mid.Y);
            var width = 4 * b.Width * h;
            var shine = 0.6 + 0.4 * Math.Sin(b.N * ph + b.Phase + 1.3);
            dc.PushOpacity(Math.Min(1, 0.66 * b.Strength * shine));
            dc.PushTransform(new MatrixTransform(m));
            dc.DrawRectangle(_kit.Beam, null, new Rect(-width / 2, -length / 2, width, length));
            dc.Pop();
            dc.Pop();
        }
        var all = new Rect(0, 0, w, h);
        dc.DrawRectangle(_kit.FallY, null, all);
        dc.DrawRectangle(_kit.FallX, null, all);
    }

    void DrawDust(DrawingContext dc, double w, double h)
    {
        var ph = Tau * (_t % Loop) / Loop;
        foreach (var s in Dust)
        {
            var y = Wrap(s.Y - s.Rise * _t / Loop);
            var edge = Intro.Ramp(y, 0, 0.08) * (1 - Intro.Ramp(y, 0.92, 1));
            if (edge < 0.01) continue;
            var x = Wrap(s.X + s.Sway * Math.Sin(s.SwayN * ph + s.SwayPhase));
            var twinkle = 0.65 + 0.35 * Math.Sin(s.TwinkleN * ph + s.TwinklePhase);
            var r = s.Radius * w / 1920 * (s.Big ? 1 : 2.2);
            dc.PushOpacity(Math.Min(1, s.Alpha * twinkle * edge * (s.Big ? 0.9 : 0.6)));
            dc.DrawEllipse((s.Big ? _kit.Bokeh : _kit.Dust)[s.Tint], null, new Point(x * w, y * h), r, r);
            dc.Pop();
        }
    }

    void DrawSilk(DrawingContext dc, double w, double h)
    {
        var ph = Tau * (_t % Loop) / Loop;
        var mid = new double[Steps + 1];
        var half = new double[Steps + 1];
        for (int k = 0; k < Ribbons.Length; k++)
        {
            var r = Ribbons[k];
            for (int i = 0; i <= Steps; i++)
            {
                var u = (double)i / Steps;
                mid[i] = h * (r.Y + r.Swing * Math.Sin(Tau * r.Waves * u + r.N * ph + r.Phase)
                    + 0.35 * r.Swing * Math.Sin(Tau * r.Ripple * u - r.RippleN * ph + r.RipplePhase));
                // Signed, so the two edges cross and the ribbon appears to twist.
                half[i] = h * r.Thick / 2 * Math.Sin(Tau * 0.8 * r.Waves * u - r.N * ph + r.RipplePhase);
            }
            Point At(int i, double side) => new(w * i / Steps, mid[i] + side * half[i]);

            var body = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var g = body.Open())
            {
                g.BeginFigure(At(0, -1), true, true);
                for (int i = 1; i <= Steps; i++) g.LineTo(At(i, -1), false, true);
                for (int i = Steps; i >= 0; i--) g.LineTo(At(i, 1), false, true);
            }
            body.Freeze();
            dc.DrawGeometry(_kit.Silk[k], null, body);

            var strands = new StreamGeometry();
            var edges = new StreamGeometry();
            using (var s = strands.Open())
            using (var e = edges.Open())
            {
                for (int n = 0; n < Strands; n++)
                {
                    var side = 2.0 * n / (Strands - 1) - 1;
                    var g = n == 0 || n == Strands - 1 ? e : s;
                    g.BeginFigure(At(0, side), false, false);
                    for (int i = 1; i <= Steps; i++) g.LineTo(At(i, side), true, true);
                }
            }
            strands.Freeze();
            edges.Freeze();
            dc.DrawGeometry(null, _kit.Strand[k], strands);
            dc.DrawGeometry(null, _kit.Edge[k], edges);
        }
    }

    void DrawAurora(DrawingContext dc, double w, double h)
    {
        if (_veils == null)
        {
            _veils = new WriteableBitmap(VeilW, VeilH, 96, 96, PixelFormats.Pbgra32, null);
            _pixels = new byte[VeilW * VeilH * 4];
        }
        var ph = Tau * (_t % Loop) / Loop;
        Span<double> y = stackalloc double[Veils.Length];
        Span<double> level = stackalloc double[Veils.Length];
        for (int col = 0; col < VeilW; col++)
        {
            var u = (double)col / (VeilW - 1);
            for (int k = 0; k < Veils.Length; k++)
            {
                var v = Veils[k];
                var a = Tau * v.Waves * u;
                y[k] = v.Y + v.Swing * Math.Sin(a + v.N * ph + v.Phase) + 0.4 * v.Swing * Math.Sin(1.9 * a - ph + 2 * v.Phase);
                // Slow bright patches along the veil, with fainter upright streaks in them.
                var patch = 0.6 + 0.4 * Math.Sin(a + 2.5 * u - v.N * ph + 1.7 * v.Phase);
                var streak = 0.88 + 0.12 * Math.Sin(Tau * (7 + 2 * k) * u + 2 * ph + v.Phase) * Math.Sin(Tau * 3 * u - ph);
                level[k] = v.Strength * patch * streak;
            }
            for (int row = 0; row < VeilH; row++)
            {
                var at = (double)row / (VeilH - 1);
                double r = 0, g = 0, b = 0, alpha = 0;
                for (int k = 0; k < Veils.Length; k++)
                {
                    var d = at - y[k];
                    var q = d / (d < 0 ? Veils[k].Up : Veils[k].Down);
                    var a = level[k] * Math.Exp(-q * q);
                    var c = _kit.Veil[Veils[k].Tint];
                    r = r * (1 - a) + c.R * a;
                    g = g * (1 - a) + c.G * a;
                    b = b * (1 - a) + c.B * a;
                    alpha = alpha * (1 - a) + a;
                }
                var i = (row * VeilW + col) * 4;
                _pixels[i] = (byte)(b + 0.5);
                _pixels[i + 1] = (byte)(g + 0.5);
                _pixels[i + 2] = (byte)(r + 0.5);
                _pixels[i + 3] = (byte)(255 * alpha + 0.5);
            }
        }
        _veils.WritePixels(new Int32Rect(0, 0, VeilW, VeilH), _pixels, VeilW * 4, 0);
        dc.DrawImage(_veils, new Rect(0, 0, w, h));
    }

    void BuildMesh(double w, double h)
    {
        _meshSize = new Size(w, h);
        Point At(int i) => new(Corners[i].X * w, Corners[i].Y * h);
        static void Trace(StreamGeometryContext g, Point a, Point b, Point c, bool filled)
        {
            g.BeginFigure(a, filled, true);
            g.LineTo(b, true, false);
            g.LineTo(c, true, false);
        }
        var seams = new StreamGeometry();
        using (var all = seams.Open())
        {
            _facets = Facets.Select(f =>
            {
                var one = new StreamGeometry();
                using (var g = one.Open()) Trace(g, At(f.A), At(f.B), At(f.C), true);
                one.Freeze();
                Trace(all, At(f.A), At(f.B), At(f.C), false);
                return (Geometry)one;
            }).ToArray();
        }
        seams.Freeze();
        _seams = seams;
    }

    void DrawFacets(DrawingContext dc, double w, double h)
    {
        if (_meshSize != new Size(w, h)) BuildMesh(w, h);
        var ph = Tau * (_t % Loop) / Loop;
        // Two soft lights circling the mesh, in screen fractions.
        double ax = 0.32 + 0.24 * Math.Cos(ph), ay = 0.36 + 0.22 * Math.Sin(ph);
        double bx = 0.72 + 0.22 * Math.Cos(2.4 - ph), by = 0.66 + 0.24 * Math.Sin(2.4 - ph);
        double Lit(Facet f, double x, double y)
        {
            double dx = (f.X - x) * w / h, dy = f.Y - y;
            return Math.Exp(-(dx * dx + dy * dy) / 0.16);
        }
        for (int i = 0; i < Facets.Length; i++)
        {
            var f = Facets[i];
            var light = Math.Min(1, Lit(f, ax, ay) + 0.8 * Lit(f, bx, by));
            var glint = 0.5 + 0.5 * Math.Sin(f.N * ph + f.Phase);
            var level = 0.22 * f.Tone + light * (0.18 + 0.42 * f.Tone) + 0.18 * glint * glint * glint;
            dc.DrawGeometry(_kit.Shade[f.Tint][(int)Math.Round(Math.Clamp(level, 0, 1) * (Shades - 1))], null, _facets[i]);
        }
        dc.DrawGeometry(null, _kit.Seam, _seams);
    }

    static double Wrap(double v) => v - Math.Floor(v);
}
