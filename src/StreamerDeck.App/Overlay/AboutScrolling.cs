using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using QRCoder;

namespace StreamerDeck.App.Overlay;

/// <summary>The About page: QR codes, the licence text, scrolling by controller or keys, and the floating scroll bar.</summary>
public partial class OverlayWindow
{
    const double AboutStep = 160;
    double _aboutTarget;

    /// <summary>Where the page is scrolled to, or is about to be.</summary>
    public double AboutOffset => _aboutTarget;

    void InitAbout()
    {
        QrGitHub.Data = QrShape("https://github.com/Liams-Electronics-Lab");
        QrYouTube.Data = QrShape("https://www.youtube.com/@Slot1Gamer");
        using var res = typeof(OverlayWindow).Assembly.GetManifestResourceStream("License.GPL-3.0.txt")!;
        using var reader = new StreamReader(res);
        LicenceText.Text = reader.ReadToEnd();
        AboutScroll.ScrollChanged += (_, _) => DrawAboutScroll();
    }

    static Geometry QrShape(string url)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
        var rows = data.ModuleMatrix;
        var shape = new StreamGeometry();
        using (var g = shape.Open())
            for (var y = 0; y < rows.Count; y++)
                for (var x = 0; x < rows[y].Length; x++)
                {
                    if (!rows[y][x]) continue;
                    g.BeginFigure(new Point(x, y), true, true);
                    g.PolyLineTo([new Point(x + 1, y), new Point(x + 1, y + 1), new Point(x, y + 1)], false, false);
                }
        shape.Freeze();
        return shape;
    }

    public void ResetAbout()
    {
        _aboutTarget = 0;
        AboutScroll.ScrollToVerticalOffset(0);
    }

    /// <summary>Moves one step down (1) or up (-1). False at that end of the page.</summary>
    public bool ScrollAbout(int direction)
    {
        AboutScroll.UpdateLayout();
        var to = Math.Clamp(_aboutTarget + direction * AboutStep, 0, AboutScroll.ScrollableHeight);
        if (Math.Abs(to - _aboutTarget) < 0.5) return false;
        _aboutTarget = to;
        AboutScroll.ScrollToVerticalOffset(to);
        return true;
    }

    void DrawAboutScroll()
    {
        // The mouse wheel scrolls the viewer directly.
        _aboutTarget = AboutScroll.VerticalOffset;
        var view = AboutScroll.ViewportHeight;
        var all = AboutScroll.ExtentHeight;
        if (view <= 0 || all <= view)
        {
            AboutThumb.Visibility = Visibility.Hidden;
            return;
        }
        AboutThumb.Visibility = Visibility.Visible;
        AboutThumb.Height = Math.Max(60, view * view / all);
        Canvas.SetTop(AboutThumb, (view - AboutThumb.Height) * AboutScroll.VerticalOffset / (all - view));

        var top = AboutLicence.TranslatePoint(new Point(0, 0), AboutScroll).Y;
        AboutLicence.Opacity = Math.Clamp((view - top) / 320, 0, 1);
    }
}
