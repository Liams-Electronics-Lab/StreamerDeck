using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace StreamerDeck.App.Overlay;

/// <summary>The start up wordmark: "Streamer" and "eck" fold into the D, then the view passes through the D.</summary>
public partial class OverlayWindow
{
    Brush? _wipeMask;
    Point _counter;
    double _flyScale, _leftTravel, _rightTravel, _wordX, _wordWidth;

    /// <summary>Colours the wordmark with the current scheme. Safe to call before the wordmark is built.</summary>
    void ApplyWordFill()
    {
        if (_wordWidth == 0) return;
        var w = Scheme.Current.Word;
        var fill = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(_wordX, 0),
            EndPoint = new Point(_wordX + _wordWidth, 0),
            GradientStops = { new(w[0], 0), new(w[1], 0.5), new(w[2], 1) },
        };
        IntroLeft.Fill = IntroD.Fill = IntroRight.Fill = IntroGlow.Fill = fill;
    }

    void BuildWordmark()
    {
        if (IntroD.Data != null) return;
        const string name = "StreamerDeck";
        const int d = 8;
        var face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        FormattedText Text(string s) => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 170, Brushes.White, 1.0);
        double Advance(int n) => Text(name[..n]).WidthIncludingTrailingWhitespace;

        var width = Advance(name.Length);
        var x = (1920 - width) / 2;
        // The D sits on the vertical centre of the screen.
        var probe = Text("D").BuildGeometry(new Point(0, 0)).Bounds;
        var y = 540 - (probe.Top + probe.Height / 2);
        Geometry Part(int from, int to) => Text(name[from..to]).BuildGeometry(new Point(x + Advance(from), y));

        var left = Part(0, d);
        var letter = Part(d, d + 1);
        var right = Part(d + 1, name.Length);
        _wordX = x;
        _wordWidth = width;
        IntroLeft.Data = left;
        IntroD.Data = letter;
        IntroRight.Data = right;
        IntroGlow.Data = new GeometryGroup { Children = { left, letter, right } };
        ApplyWordFill();

        // The letters vanish where they meet the D. The hosts stay put while the paths inside them move.
        var edge = letter.Bounds;
        var leftEdge = edge.Left + 2;
        var rightEdge = edge.Right - 2;
        LeftHost.Clip = new RectangleGeometry(new Rect(0, 0, leftEdge, 1080));
        RightHost.Clip = new RectangleGeometry(new Rect(rightEdge, 0, 1920 - rightEdge, 1080));
        _leftTravel = leftEdge - left.Bounds.Left;
        _rightTravel = right.Bounds.Right - rightEdge;

        // The smallest figure of a D is its hole. The final scale makes the hole larger than the screen.
        var hole = letter.GetOutlinedPathGeometry().Figures
            .Select(f => new PathGeometry([f]).Bounds)
            .MinBy(b => b.Width * b.Height);
        _counter = new Point(hole.Left + hole.Width * 0.45, hole.Top + hole.Height / 2);
        _flyScale = 1.3 * Math.Max(1920 / (hole.Width * 0.6), 1080 / (hole.Height * 0.6));
        FlyScale.CenterX = _counter.X;
        FlyScale.CenterY = _counter.Y;
        _wipeMask = IntroWord.OpacityMask;
    }

    void PoseWordmark(double t)
    {
        BuildWordmark();
        // The soft edge of the wipe is a quarter of the word wide and starts and ends outside it. The mask goes once it is done.
        var wipe = Intro.Wipe(t) * 1.25;
        WipeSolid.Offset = wipe - 0.25;
        WipeClear.Offset = wipe;
        IntroWord.OpacityMask = wipe < 1.25 ? _wipeMask : null;

        var fold = Intro.Collapse(t);
        LeftShift.X = _leftTravel * fold;
        RightShift.X = -_rightTravel * fold;
        IntroLeft.Visibility = IntroRight.Visibility = fold < 1 ? Visibility.Visible : Visibility.Hidden;
        IntroGlow.Opacity = 0.65 * (1 - fold);
        IntroGlow.Visibility = fold < 1 ? Visibility.Visible : Visibility.Hidden;
        StageShift.X = (960 - _counter.X) * fold;
        StageShift.Y = (540 - _counter.Y) * fold;

        // Exponential, so the approach looks like constant acceleration towards the letter and not a late jump.
        var fly = Intro.Fly(t);
        FlyScale.ScaleX = FlyScale.ScaleY = Math.Pow(_flyScale, fly);
        IntroD.Visibility = fly < 1 ? Visibility.Visible : Visibility.Hidden;
    }
}
