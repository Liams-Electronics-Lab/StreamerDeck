using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using StreamerDeck.App.Input;
using StreamerDeck.Core;

namespace StreamerDeck.App.Overlay;

/// <summary>The in-stream bar window: full screen and transparent, with the bar at the top centre. Takes focus so the stream stops getting the pad.</summary>
public partial class StreamBarWindow : Window
{
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int index, int value);
    static readonly IntPtr HWND_TOPMOST = new(-1);

    IntPtr _previousForeground;
    public bool IsOpen { get; private set; }
    public CursorKeeper Pointer { get; }
    public IntPtr Handle => new WindowInteropHelper(this).Handle;
    /// <summary>The window that was in front when the bar opened, which is the stream.</summary>
    public IntPtr StreamWindow => _previousForeground;
    /// <summary>A navigation command from the keyboard while the bar has focus.</summary>
    public event Action<Cmd>? Command;
    /// <summary>Enter went down or came up. Select is split in two so a long press can be told from a short one.</summary>
    public event Action? SelectPressed, SelectReleased;

    /// <summary>Takes in <see cref="Scheme.Current"/>: the pill, its light and the panel colours.</summary>
    public void ApplyScheme() => Scheme.Current.Apply(Resources);

    public StreamBarWindow(BarModel model)
    {
        DataContext = model;
        InitializeComponent();
        Pointer = new CursorKeeper(this);
        ApplyScheme();
        PreviewKeyDown += (_, e) =>
        {
            if (Commands.From(e.Key) is not { } cmd) return;
            e.Handled = true;
            // Holding Enter or Escape must not act or close twice; arrows repeat.
            if (e.IsRepeat && cmd is Cmd.Select or Cmd.Back) return;
            if (cmd == Cmd.Select) SelectPressed?.Invoke(); else Command?.Invoke(cmd);
        };
        PreviewKeyUp += (_, e) =>
        {
            if (Commands.From(e.Key) != Cmd.Select) return;
            e.Handled = true;
            SelectReleased?.Invoke();
        };
        SourceInitialized += (_, _) =>
        {
            // Tool window: never in Alt+Tab.
            var h = new WindowInteropHelper(this).Handle;
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80); // GWL_EXSTYLE |= WS_EX_TOOLWINDOW
        };
    }

    public void Open()
    {
        _previousForeground = ForegroundWindow.Current;
        Left = 0;
        Top = 0;
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;
        if (!IsVisible) Show();
        IsOpen = true;
        var h = new WindowInteropHelper(this).Handle;
        SetWindowPos(h, HWND_TOPMOST, 0, 0, 0, 0, 0x1 | 0x2 | 0x40); // NOSIZE | NOMOVE | SHOWWINDOW
        var focused = ForegroundWindow.Force(h);
        Activate();
        Log.Info("bar", "opened", ("focus", focused));
        Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    public void Dismiss(bool restoreFocus)
    {
        if (!IsOpen) return;
        IsOpen = false;
        Hide();
        Log.Info("bar", "closed");
        // Hand focus back to what was in front (the stream), so its controller input resumes.
        if (restoreFocus && _previousForeground != IntPtr.Zero) ForegroundWindow.Force(_previousForeground);
    }

    /// <summary>Renders the bar as drawn (1920x1080 design size) over black, to a PNG, for the render test.</summary>
    public void SaveRender(string path)
    {
        Root.BeginAnimation(OpacityProperty, null);
        Root.Opacity = 1;
        Root.Measure(new Size(1920, 1080));
        Root.Arrange(new Rect(0, 0, 1920, 1080));
        Root.UpdateLayout();
        var rtb = new RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, 1920, 1080)); // black stands in for the stream behind the bar
            dc.DrawRectangle(new VisualBrush(Root), null, new Rect(0, 0, 1920, 1080));
        }
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
