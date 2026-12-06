using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using StreamerDeck.App.Input;
using StreamerDeck.Core;

namespace StreamerDeck.App.Overlay;

public sealed class LevelBrush : IValueConverter
{
    static readonly Brush Ok = Frozen("#3DDC97"), Warn = Frozen("#FFC24B"), Bad = Frozen("#FF5C7A"), Info = Frozen("#8FA3FF");
    static Brush Frozen(string c) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return b; }
    public object Convert(object value, Type t, object p, CultureInfo c) => value switch { Level.Ok => Ok, Level.Warn => Warn, Level.Bad => Bad, _ => Info };
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Multiplies a number by the converter parameter (the tab underline is 90 percent of the name).</summary>
public sealed class ScaleConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) =>
        value is double d && double.TryParse(p as string, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? d * f : 0d;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public partial class OverlayWindow : Window
{
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int index, int value);
    static readonly IntPtr HWND_TOPMOST = new(-1), HWND_BOTTOM = new(1);

    IntPtr _previousForeground;
    public OverlayModel Model { get; }
    public CursorKeeper Pointer { get; }
    public bool IsOpen { get; private set; }
    IntPtr Handle => new WindowInteropHelper(this).Handle;
    public bool HasForeground => IsOpen && ForegroundWindow.Current == Handle;
    /// <summary>A navigation command from the keyboard while the overlay has focus.</summary>
    public event Action<Cmd>? Command;
    /// <summary>Enter went down or came up. Select is split in two so a long press on a host tile can be told from a short one.</summary>
    public event Action? SelectPressed, SelectReleased;

    /// <summary>The mouse moved in the colour picker.</summary>
    public event Action? PickerUsed;
    /// <summary>The hex code or Save of the colour picker was clicked.</summary>
    public event Action<PickFocus>? PickerClicked;

    public OverlayWindow(OverlayModel model)
    {
        Model = model;
        DataContext = model;
        InitializeComponent();
        Pointer = new CursorKeeper(this);
        PickWheel.Attach(model.Picker);
        PickWheel.Used += () => PickerUsed?.Invoke();
        PickHex.MouseLeftButtonUp += (_, _) => PickerClicked?.Invoke(PickFocus.Hex);
        PickSave.MouseLeftButtonUp += (_, _) => PickerClicked?.Invoke(PickFocus.Save);
        ApplyScheme();
        InitAbout();
        // Keep the selected setting on screen while the list scrolls.
        model.Settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(SettingsModel.Index)) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (SettingsList.ItemContainerGenerator.ContainerFromIndex(model.Settings.Index) is FrameworkElement fe)
                    fe.BringIntoView(new Rect(0, -60, fe.ActualWidth, fe.ActualHeight + 120));
            }, System.Windows.Threading.DispatcherPriority.Loaded);
        };
        model.Games.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(GamesModel.Index)) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (GamesList.ItemContainerGenerator.ContainerFromIndex(model.Games.Index) is FrameworkElement fe)
                    fe.BringIntoView(new Rect(0, -20, fe.ActualWidth, fe.ActualHeight + 40));
            }, System.Windows.Threading.DispatcherPriority.Loaded);
        };
        model.Home.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(HomeModel.Index)) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (HostsList.ItemContainerGenerator.ContainerFromIndex(model.Home.Index) is FrameworkElement fe)
                    fe.BringIntoView(new Rect(-20, 0, fe.ActualWidth + 40, fe.ActualHeight));
            }, System.Windows.Threading.DispatcherPriority.Loaded);
        };
        PreviewKeyDown += (_, e) =>
        {
            if (Commands.From(e.Key) is not { } cmd) return;
            e.Handled = true;
            // Holding Enter or Escape must not select or close twice; arrows repeat.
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

    void CoverPrimaryScreen()
    {
        // SystemParameters are already in WPF units for the primary screen's DPI.
        Left = 0;
        Top = 0;
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;
    }

    public void Open()
    {
        _previousForeground = ForegroundWindow.Current;
        CoverPrimaryScreen();
        if (!IsVisible) Show();
        IsOpen = true;
        Topmost = true;
        // The start up sequence lets the motion begin when its reveal starts.
        Backdrop.Run(IntroLayer.Visibility != Visibility.Visible);
        var focused = TakeFront();
        Log.Info("overlay", "opened", ("focus", focused));

        // The start up sequence draws its own entrance from a black first frame.
        if (IntroLayer.Visibility == Visibility.Visible)
        {
            Root.BeginAnimation(OpacityProperty, null);
            Root.Opacity = 1;
            return;
        }
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        var grow = new DoubleAnimation(0.975, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        Root.BeginAnimation(OpacityProperty, fade);
        RootScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        RootScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
    }

    /// <summary>drift, silk, aurora, facets or static, from the Background setting.</summary>
    public void SetBackdrop(string mode) => Backdrop.Mode = mode;

    /// <summary>Takes in <see cref="Scheme.Current"/>: the accents, the backdrop palette and the start up wordmark.</summary>
    public void ApplyScheme()
    {
        var s = Scheme.Current;
        s.Apply(Resources);
        Backdrop.Palette = s.Palette;
        ApplyWordFill();
    }

    public string BackdropMode => Backdrop.Mode;

    public bool BackdropRunning => Backdrop.Running;

    /// <summary>Draws the start up sequence as it is <paramref name="t"/> seconds in.</summary>
    public void PoseIntro(double t)
    {
        IntroLayer.Visibility = Visibility.Visible;
        IntroLayer.Opacity = Intro.Cover(t);
        if (t >= Intro.RevealStart) Backdrop.Run(true);
        IntroScale.ScaleX = IntroScale.ScaleY = Intro.Scale(t);
        // The panel and rings leave as the name folds up.
        var around = 1 - Intro.Collapse(t);
        IntroPanel.Opacity = Intro.Panel(t) * around;
        IntroRing1.Visibility = IntroRing2.Visibility = around > 0 ? Visibility.Visible : Visibility.Hidden;
        PoseWordmark(t);
        PoseRing(IntroRing1, Intro.Ring(t, 0.9));
        PoseRing(IntroRing2, Intro.Ring(t, 1.5));
        PageGrid.Opacity = Intro.Content(t);
        ContentShift.Y = Intro.Rise * (1 - Intro.Content(t));
    }

    static void PoseRing(System.Windows.Shapes.Shape ring, (double Scale, double Opacity, double Angle) pose)
    {
        var size = (ScaleTransform)ring.RenderTransform;
        size.ScaleX = size.ScaleY = pose.Scale;
        ring.Opacity = pose.Opacity;
        ((RotateTransform)ring.Stroke.RelativeTransform).Angle = pose.Angle;
    }

    /// <summary>Removes the start up cover and leaves the page as it is normally drawn.</summary>
    public void ClearIntro()
    {
        IntroLayer.Visibility = Visibility.Collapsed;
        Backdrop.Run(IsOpen);
        PageGrid.Opacity = 1;
        ContentShift.Y = 0;
    }

    /// <summary>A short shake left and right of the focused item, for a move that ran into the end of a list.</summary>
    public void Shake()
    {
        var m = Model;
        if (m.IsAbout && !m.CrumbsFocused)
        {
            ShakeElement(AboutBody);
            return;
        }
        System.Windows.Controls.ItemsControl? list = null;
        var i = 0;
        if (m.CrumbsFocused) (list, i) = (CrumbsList, m.CrumbIndex);
        else if (m.TabsFocused) (list, i) = (TabsList, m.TabIndex);
        else if (m.IsHome) (list, i) = (HostsList, m.Home.Index);
        else if (m.IsApps) (list, i) = (GamesList, m.Games.Index);
        else if (m.IsPower) (list, i) = (PowerList, m.PowerIndex);
        else if (m.ShowSettings) (list, i) = (SettingsList, m.Settings.Index);
        if (list?.ItemContainerGenerator.ContainerFromIndex(i) is FrameworkElement fe) ShakeElement(fe);
    }

    static void ShakeElement(FrameworkElement fe)
    {
        var shift = new TranslateTransform();
        fe.RenderTransform = shift;
        var anim = new DoubleAnimationUsingKeyFrames();
        foreach (var (ms, x) in new[] { (0, 0.0), (50, -6.0), (100, 6.0), (150, -4.0), (200, 0.0) })
            anim.KeyFrames.Add(new LinearDoubleKeyFrame(x, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms))));
        shift.BeginAnimation(TranslateTransform.XProperty, anim);
    }

    /// <summary>Puts the frame above the other windows and gives it the focus. False when Windows refused.</summary>
    public bool TakeFront()
    {
        var h = Handle;
        SetWindowPos(h, HWND_TOPMOST, 0, 0, 0, 0, 0x1 | 0x2 | 0x40); // NOSIZE | NOMOVE | SHOWWINDOW
        var ok = ForegroundWindow.Force(h);
        if (ok) Activate();
        return ok;
    }

    /// <summary>
    /// Stops keeping the frame above other windows. Without the focus it also goes to the bottom: leaving the topmost band
    /// alone would still put it over the window that has the focus.
    /// </summary>
    public void YieldFront()
    {
        if (!Topmost) return;
        Topmost = false;
        if (!HasForeground) SetWindowPos(Handle, HWND_BOTTOM, 0, 0, 0, 0, 0x1 | 0x2 | 0x10); // NOSIZE | NOMOVE | NOACTIVATE
    }

    public void Dismiss(bool restoreFocus)
    {
        if (!IsOpen) return;
        IsOpen = false;
        Backdrop.Run(false);
        Hide();
        Log.Info("overlay", "closed");
        // Hand focus back to what was in front (the stream), so its controller input resumes.
        if (restoreFocus && _previousForeground != IntPtr.Zero) ForegroundWindow.Force(_previousForeground);
    }

    /// <summary>Renders the overlay exactly as drawn (1920x1080 design size) to a PNG, for the render test.</summary>
    public void SaveRender(string path, int width = 1920, int height = 1080)
    {
        Backdrop.Pose(6);
        Root.BeginAnimation(OpacityProperty, null);
        Root.Opacity = 1;
        RootScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        RootScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        RootScale.ScaleX = RootScale.ScaleY = 1;
        Root.Measure(new Size(1920, 1080));
        Root.Arrange(new Rect(0, 0, 1920, 1080));
        Root.UpdateLayout();
        var rtb = new RenderTargetBitmap(width, height, 96 * width / 1920.0, 96 * height / 1080.0, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, 1920, 1080)); // black stands in for the stream behind the overlay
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
