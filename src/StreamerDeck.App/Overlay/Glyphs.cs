using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using StreamerDeck.App.Input;

namespace StreamerDeck.App.Overlay;

/// <summary>
/// Names and pictures of the controller buttons per device. Texts carry tokens such as {A} or {Menu}, filled in when
/// shown. The tokens follow XInput's buttons; {Start} is the Menu button as Moonlight calls it, and {Back} is the key
/// that deletes on the keyboard and B on a pad.
/// </summary>
public static partial class Glyphs
{
    [GeneratedRegex(@"\{(A|B|X|Y|View|Menu|Start|Guide|Back)\}")]
    private static partial Regex TokenPattern();

    static bool IsPlayStation(InputKind kind) => kind is InputKind.PlayStation3 or InputKind.PlayStation4 or InputKind.PlayStation5;

    /// <summary>The label of a button, empty when the device has none.</summary>
    public static string Label(string button, InputKind kind) => kind switch
    {
        InputKind.Keyboard => button switch { "A" => "Enter", "B" => "Esc", "Back" => "Backspace", _ => "" },
        InputKind.PlayStation3 => button switch
        {
            "A" => "Cross", "B" => "Circle", "X" => "Square", "Y" => "Triangle",
            "View" => "Select", "Menu" or "Start" => "Start", "Guide" => "PS button", "Back" => "Circle",
            _ => "",
        },
        InputKind.PlayStation4 or InputKind.PlayStation5 => button switch
        {
            "A" => "Cross", "B" or "Back" => "Circle", "X" => "Square", "Y" => "Triangle",
            "View" => kind == InputKind.PlayStation4 ? "Share" : "Create",
            "Menu" or "Start" => "Options",
            "Guide" => "PS button",
            _ => "",
        },
        _ => button switch { "Guide" => "Xbox button", "Back" => "B", _ => button },
    };

    /// <summary>The picture of a button (file name without extension), null when the device has none.</summary>
    public static string? Picture(string button, InputKind kind)
    {
        if (kind == InputKind.Keyboard) return button switch { "A" => "enter", "B" => "esc", "Back" => "backspace", _ => null };
        if (IsPlayStation(kind))
            return button switch
            {
                "A" => "cross", "B" or "Back" => "circle", "X" => "square", "Y" => "triangle",
                "View" => "select", "Menu" or "Start" => "start", _ => null,
            };
        // The Xbox One and Series files are named after Moonlight's button names the other way round: the two squares
        // are View, the three lines are Menu (Moonlight's Start).
        return button switch
        {
            "A" => "a", "B" or "Back" => "b", "X" => "x", "Y" => "y",
            "View" => kind == InputKind.Xbox ? "xbox-view" : "select",
            "Menu" or "Start" => kind == InputKind.Xbox ? "xbox-menu" : "start",
            _ => null,
        };
    }

    /// <summary>Image height as a multiple of the font size. START and SELECT carry a caption, so they are drawn larger.</summary>
    public static double Scale(string image) => image switch
    {
        "start" or "select" => 1.7,
        "enter" or "esc" or "backspace" => 1.35,
        "xbox-view" or "xbox-menu" => 1.4,
        _ => 1.25,
    };

    /// <summary>A button the device lacks (anything but Enter, Esc and Backspace on the keyboard) is named after <paramref name="pad"/>.</summary>
    static (string Button, InputKind Kind) Pick(string button, InputKind kind, InputKind pad) =>
        kind == InputKind.Keyboard && button is not ("A" or "B" or "Back") ? (button, pad) : (button, kind);

    public static string Expand(string text, InputKind kind, InputKind pad)
    {
        if (!text.Contains('{')) return text;
        return TokenPattern().Replace(text, m =>
        {
            var (b, k) = Pick(m.Groups[1].Value, kind, pad);
            return Label(b, k);
        });
    }

    /// <summary>A text cut into runs of plain text and buttons. A button without a picture keeps its label.</summary>
    public static List<(string Text, string? Image)> Parts(string text, InputKind kind, InputKind pad)
    {
        var parts = new List<(string, string?)>();
        var at = 0;
        foreach (Match m in TokenPattern().Matches(text))
        {
            if (m.Index > at) parts.Add((text[at..m.Index], null));
            var (b, k) = Pick(m.Groups[1].Value, kind, pad);
            parts.Add((Label(b, k), Picture(b, k)));
            at = m.Index + m.Length;
        }
        if (at < text.Length) parts.Add((text[at..], null));
        return parts;
    }

    static readonly Dictionary<string, BitmapImage> Cache = [];

    public static BitmapImage Bitmap(string name)
    {
        if (Cache.TryGetValue(name, out var bmp)) return bmp;
        bmp = new BitmapImage(new Uri($"pack://application:,,,/Assets/Legends/{name}.png", UriKind.Absolute));
        bmp.Freeze();
        return Cache[name] = bmp;
    }

    /// <summary>Fills a text block with the text and the button pictures of the devices. Pictures follow the block's font size.</summary>
    public static void Fill(TextBlock tb, string text, InputDevices d)
    {
        tb.Inlines.Clear();
        foreach (var (t, img) in Parts(text, d.Last, d.Pad))
        {
            if (img == null) { tb.Inlines.Add(new Run(t)); continue; }
            var pic = new Image { Source = Bitmap(img), Stretch = Stretch.Uniform, Margin = new Thickness(3, 0, 3, 0) };
            RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
            pic.SetBinding(FrameworkElement.HeightProperty, new Binding(nameof(TextBlock.FontSize)) { Source = tb, Converter = FontScaleConverter.Instance, ConverterParameter = Scale(img) });
            tb.Inlines.Add(new InlineUIContainer(pic) { BaselineAlignment = BaselineAlignment.Center });
        }
    }
}

/// <summary>The last input device and the last controller, which together decide what the legends say.</summary>
public readonly record struct InputDevices(InputKind Last, InputKind Pad);

public sealed class Legend : Observable
{
    InputDevices _devices = new(InputKind.Generic, InputKind.Generic);
    public InputDevices Devices { get => _devices; set => Set(ref _devices, value); }
    public string Expand(string text) => Glyphs.Expand(text, _devices.Last, _devices.Pad);
}

/// <summary>
/// <c>LegendText.Source</c> on a text block is a text with button tokens, drawn with the button pictures of the devices.
/// <c>LegendText.Devices</c> is set once on a window and inherited by every block below it.
/// </summary>
public static class LegendText
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.RegisterAttached(
        "Source", typeof(string), typeof(LegendText), new PropertyMetadata(null, (d, _) => Refresh(d)));

    public static readonly DependencyProperty DevicesProperty = DependencyProperty.RegisterAttached(
        "Devices", typeof(InputDevices), typeof(LegendText),
        new FrameworkPropertyMetadata(new InputDevices(InputKind.Generic, InputKind.Generic), FrameworkPropertyMetadataOptions.Inherits, (d, _) => Refresh(d)));

    public static string? GetSource(DependencyObject d) => (string?)d.GetValue(SourceProperty);
    public static void SetSource(DependencyObject d, string? v) => d.SetValue(SourceProperty, v);
    public static InputDevices GetDevices(DependencyObject d) => (InputDevices)d.GetValue(DevicesProperty);
    public static void SetDevices(DependencyObject d, InputDevices v) => d.SetValue(DevicesProperty, v);

    static void Refresh(DependencyObject d)
    {
        if (d is TextBlock tb && GetSource(tb) is { } text) Glyphs.Fill(tb, text, GetDevices(tb));
    }
}

/// <summary>Multiplies a number by the converter parameter.</summary>
public sealed class FontScaleConverter : IValueConverter
{
    public static readonly FontScaleConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => (double)value * (double)parameter;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
