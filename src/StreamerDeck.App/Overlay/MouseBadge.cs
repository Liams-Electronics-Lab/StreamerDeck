using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Runtime.InteropServices;
using StreamerDeck.App.Input;

namespace StreamerDeck.App.Overlay;

/// <summary>
/// A small click-through pill at the top of the screen over a stream. It shows how to turn Moonlight's mouse mode on or off
/// (the prompt, after the bar's Mouse mode button) and, while the mode is on, the buttons that work.
/// </summary>
public sealed class MouseBadge : Window
{
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);

    readonly TextBlock _hint;
    readonly Border _dot, _frame;
    System.Windows.Threading.DispatcherTimer? _timer;
    InputKind _pad = InputKind.Generic;
    string _template = Hint;

    /// <summary>The prompt is showing: the mode has not changed yet.</summary>
    public bool Prompting { get; private set; }

    /// <summary>Colours the icon disc and the border with <see cref="Scheme.Current"/>.</summary>
    public void ApplyScheme()
    {
        var s = Scheme.Current;
        _dot.Background = new LinearGradientBrush(s.TileLight, s.TileDark, 45);
        _frame.BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, s.TileLight.R, s.TileLight.G, s.TileLight.B));
    }

    public MouseBadge()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        IsHitTestVisible = false;

        var icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        _hint = new TextBlock
        {
            FontSize = 17, Foreground = new SolidColorBrush(Color.FromRgb(0xA9, 0xA6, 0xC8)), Margin = new Thickness(18, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        _dot = new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(17),
            Child = new TextBlock { Text = "", FontFamily = icons, FontSize = 17, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        row.Children.Add(_dot);
        row.Children.Add(new TextBlock { Text = "Mouse mode", FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(_hint);
        _frame = new Border
        {
            CornerRadius = new CornerRadius(26), Padding = new Thickness(10, 9, 24, 9), Margin = new Thickness(24),
            Background = new SolidColorBrush(Color.FromArgb(0xEE, 0x16, 0x14, 0x22)),
            BorderThickness = new Thickness(1.5),
            Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 0, Opacity = 0.5 },
            Child = row,
        };
        Content = _frame;
        ApplyScheme();
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            // Click-through, never focused, not in Alt+Tab: WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x20 | 0x80000 | 0x80 | 0x08000000);
        };
        Loaded += (_, _) => Place();
        SizeChanged += (_, _) => Place();
    }

    /// <summary>The hint as shown, with the button names in place of the pictures.</summary>
    public string Text => Glyphs.Expand(_template, _pad, _pad);

    /// <summary>Mouse mode is the controller's, so the pill names the last controller even after keyboard input.</summary>
    public void SetPad(InputKind pad)
    {
        _pad = pad;
        Write(_template);
    }

    void Write(string template)
    {
        _template = template;
        Glyphs.Fill(_hint, template, new InputDevices(_pad, _pad));
    }

    // Moonlight's mouse mode moves with the left stick and clicks with A and B; Y and X held is StreamerDeck's keyboard.
    const string Hint = "{A} click   ·   {B} right click   ·   hold {Y} and {X} for 5 seconds for the keyboard   ·   hold {View} + {Menu} for the bar   ·   hold {Start} to turn off";
    const string PromptOn = "Hold {Start} for 1 second to turn on";
    const string PromptOff = "Hold {Start} for 1 second to turn off";

    void Place()
    {
        Left = (SystemParameters.PrimaryScreenWidth - ActualWidth) / 2;
        Top = 0;
    }

    /// <summary>Shows how to toggle the mode. Hides by itself after a few seconds if nothing changes.</summary>
    public void ShowPrompt(bool modeIsOn)
    {
        _timer?.Stop();
        Prompting = true;
        Write(modeIsOn ? PromptOff : PromptOn);
        _hint.Visibility = Visibility.Visible;
        Show();
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        _timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        _timer.Tick += (_, _) => HidePrompt();
        _timer.Start();
    }

    public void HidePrompt()
    {
        if (!Prompting) return;
        HideBadge();
    }

    public void ShowBadge()
    {
        _timer?.Stop();
        Prompting = false;
        Write(Hint);
        _hint.Visibility = Visibility.Visible;
        Show();
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        // The hint fades after a few seconds; the pill itself stays as a reminder.
        _timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        _timer.Tick += (_, _) => { _timer.Stop(); _hint.Visibility = Visibility.Collapsed; BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.75, TimeSpan.FromMilliseconds(400))); };
        _timer.Start();
    }

    public void HideBadge()
    {
        _timer?.Stop();
        Prompting = false;
        Hide();
    }
}
