using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace StreamerDeck.App.Overlay;

/// <summary>
/// Full screen page shown while the streaming client connects, so its own window (title bar and all) is never seen.
/// It never takes focus; the stream window gets it back when this page goes away.
/// </summary>
public partial class SplashWindow : Window
{
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    static readonly IntPtr HWND_TOPMOST = new(-1);

    public SplashWindow()
    {
        InitializeComponent();
        // The page has nothing to point at: the cursor goes away a moment after it appears.
        _ = new CursorKeeper(this) { HideWhenIdle = () => true };
        Scheme.Current.Apply(Resources);
    }

    /// <summary>Sets the texts without showing the window (the demo render uses this).</summary>
    public void Prepare(string title, string subtitle, string status)
    {
        TitleText.Text = title;
        SubText.Text = subtitle;
        StatusText.Text = status;
    }

    public void Open(string title, string subtitle, string status)
    {
        Prepare(title, subtitle, status);
        Left = 0;
        Top = 0;
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;
        Show();
        Raise();
        Spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.4)) { RepeatBehavior = RepeatBehavior.Forever });
        Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
    }

    public void SetStatus(string text) => StatusText.Text = text;

    /// <summary>Puts the page back on top without activating it.</summary>
    public void Raise()
    {
        var h = new WindowInteropHelper(this).Handle;
        if (h != IntPtr.Zero) SetWindowPos(h, HWND_TOPMOST, 0, 0, 0, 0, 0x1 | 0x2 | 0x10); // NOSIZE | NOMOVE | NOACTIVATE
    }

    /// <summary>Fades out, closes, then calls <paramref name="done"/>.</summary>
    public void Dismiss(Action? done)
    {
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(200));
        fade.Completed += (_, _) =>
        {
            Close();
            done?.Invoke();
        };
        Root.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>Renders the page as drawn (1920x1080 design size) to a PNG.</summary>
    public void SaveRender(string path)
    {
        Root.Measure(new Size(1920, 1080));
        Root.Arrange(new Rect(0, 0, 1920, 1080));
        Root.UpdateLayout();
        var rtb = new RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) dc.DrawRectangle(new VisualBrush(Root), null, new Rect(0, 0, 1920, 1080));
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
