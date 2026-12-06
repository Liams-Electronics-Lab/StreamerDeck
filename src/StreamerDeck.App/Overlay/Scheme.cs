using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace StreamerDeck.App.Overlay;

/// <summary>
/// One colour scheme: the backdrop palette plus the accents of the frame, the in-stream bar, the connecting page and the start up
/// sequence. A window takes it in with <see cref="Apply"/>, which swaps the brushes, effects and colours its XAML refers to by key
/// (DynamicResource), so a change shows at once.
/// </summary>
public sealed record Scheme(
    string Id, string Name, BackdropPalette Palette,
    Color TileLight, Color TileDark, Color Shadow, Color TileSub, Color Ring, Color IntroPale, Color IntroEnd,
    Color PillTop, Color PillBottom, Color PillLight, Color PillShadow, Color Panel, Color[] Word)
{
    /// <summary>The mouse cursor: a colour that stands out from this scheme's glows and accents.</summary>
    public Color Pointer { get; init; }

    static Color C(string hex) => (Color)ColorConverter.ConvertFromString("#" + hex);

    static Scheme Make(string id, string name,
        string base0, string base1, string base2, string glow1, byte a1, string glow2, byte a2, string accent, string pale,
        string tileLight, string tileDark, string shadow, string tileSub, string ring, string introPale, string introEnd,
        string pillTop, string pillBottom, string pillLight, string pillShadow, string panel, string word0, string word1, string word2) =>
        new(id, name, new BackdropPalette(C(base0), C(base1), C(base2), C(glow1), a1, C(glow2), a2, C(accent), C(pale)),
            C(tileLight), C(tileDark), C(shadow), C(tileSub), C(ring), C(introPale), C(introEnd),
            C(pillTop), C(pillBottom), C(pillLight), C(pillShadow), C(panel), [C(word0), C(word1), C(word2)]);

    /// <summary>The original look. Every value is what the XAML held before colour schemes.</summary>
    public static readonly Scheme Winter = Make("winter", "Winter",
        "0A0912", "0D0B18", "070710", "7C5CFF", 0x44, "2BD4C4", 0x2A, "886AFF", "CFC6FF",
        "9479FF", "5B3BE6", "7C5CFF", "E4DEFF", "B7A4FF", "D9CFFF", "4FA8FF",
        "8A55E8", "5B2FB8", "B79BFF", "2A0F5C", "231646", "C3B2FF", "8A68FF", "4F9DFF") with { Pointer = C("FFFF00") };

    public static readonly Scheme Autumn = Make("autumn", "Autumn",
        "120A08", "170D0A", "0E0807", "FF7A2F", 0x44, "D6303A", 0x2E, "FF8A3D", "FFD9B8",
        "FF9A4D", "C7391F", "FF7A2F", "FFE6D1", "FFB98A", "FFE0C8", "E0383F",
        "F0782E", "B23A16", "FFB98A", "4A1608", "3A1C10", "FFD3A8", "FF8A3D", "E0383F") with { Pointer = C("40E0D0") };

    public static readonly Scheme Spring = Make("spring", "Spring",
        "0F0912", "140C18", "0B070F", "FF6FB5", 0x44, "2FD6C8", 0x2E, "FF7FBF", "FFD3EA",
        "FF8EC4", "C23A8E", "FF6FB5", "FFE6F3", "FFA8D2", "FFD9EC", "3CD9CB",
        "F0609F", "A32F78", "FFA8D2", "4A0F30", "381530", "FFD0EA", "FF7FBF", "3CD9CB") with { Pointer = C("00FF00") };

    public static readonly Scheme Summer = Make("summer", "Summer",
        "07110C", "0A150F", "050D09", "3DDC84", 0x40, "F2D43A", 0x28, "4EE08E", "D8F7B8",
        "43D68A", "17824A", "3DDC84", "E6FBD8", "9BF0BE", "E4FAC8", "22A872",
        "35C27C", "14773F", "9BF0BE", "06361C", "12301F", "F4F09A", "4EE08E", "22A872") with { Pointer = C("FF6820") };

    public static readonly Scheme[] All = [Winter, Autumn, Spring, Summer];

    /// <summary>The ids of the schemes that are built, in the order of the Colour scheme row.</summary>
    public static string[] Ids => [.. All.Select(s => s.Id)];

    public static Scheme Of(string id) => All.FirstOrDefault(s => s.Id == id) ?? Winter;

    /// <summary>The id of the scheme made from the three picked colours.</summary>
    public const string CustomId = "custom";

    /// <summary>The schemes the setting accepts: the built ones and Custom.</summary>
    public static bool IsKnown(string id) => id == CustomId || All.Any(s => s.Id == id);

    /// <summary>The colours Custom starts from: Winter's glows and accent.</summary>
    public const string DefaultMain = "7C5CFF", DefaultGlow = "2BD4C4", DefaultAccent = "9479FF", DefaultCursor = "FFFF00";

    /// <summary>
    /// A scheme made from four colours: the main glow, the second glow, the accent and the mouse cursor. The dark base follows the hue of the main
    /// colour and every other value is derived from the accent the way Winter's are, so any three colours give a readable frame.
    /// </summary>
    public static Scheme Custom(Color main, Color glow, Color accent, Color pointer)
    {
        var (mh, ms, _) = Hsv.From(main);
        var (ah, asat, av) = Hsv.From(accent);
        var tint = 0.5 * Math.Min(1, ms * 3);
        var white = Colors.White;
        Color Up(double s, double v) => Hsv.ToColor(ah, Math.Min(1, asat + s), av * v);
        return new Scheme(CustomId, "Custom",
            new BackdropPalette(Hsv.ToColor(mh, tint, 0.07), Hsv.ToColor(mh, tint, 0.094), Hsv.ToColor(mh, tint, 0.063),
                main, 0x44, glow, 0x2A, accent, Hsv.Mix(accent, white, 0.7)),
            accent, Up(0.22, 0.88), main, Hsv.Mix(accent, white, 0.75), Hsv.Mix(accent, white, 0.35), Hsv.Mix(accent, white, 0.65), glow,
            Up(0.1, 0.9), Up(0.22, 0.7), Hsv.Mix(accent, white, 0.33), Hsv.ToColor(ah, 0.8, 0.36),
            Hsv.ToColor(mh, 0.69 * Math.Min(1, ms * 2), 0.27),
            [Hsv.Mix(accent, white, 0.45), Up(0.15, 0.95), glow]) { Pointer = pointer };
    }

    /// <summary>The scheme in use. Windows read it when they are made; the controller sets it from the setting.</summary>
    public static Scheme Current { get; set; } = Winter;

    static Color Alpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    static T Fix<T>(T f) where T : Freezable { f.Freeze(); return f; }

    static SolidColorBrush Solid(Color c) => Fix(new SolidColorBrush(c));

    static DropShadowEffect Glow(Color c, double blur, double opacity) =>
        Fix(new DropShadowEffect { Color = c, BlurRadius = blur, ShadowDepth = 0, Opacity = opacity });

    /// <summary>Puts this scheme's brushes, effects and colours into a window's resources under the keys the XAML uses.</summary>
    public void Apply(ResourceDictionary r)
    {
        r["Accent"] = Fix(new LinearGradientBrush(TileLight, TileDark, new Point(0, 0), new Point(1, 1)));
        r["AccentText"] = Solid(TileLight);
        r["AccentThumb"] = Solid(Alpha(TileLight, 0xCC));
        r["AccentBorder"] = Solid(Alpha(TileLight, 0x66));
        r["AccentRing"] = Solid(Ring);
        r["AccentRingFill"] = Solid(Alpha(Shadow, 0x2A));
        r["TileSub"] = Solid(TileSub);

        r["Glow26"] = Glow(Shadow, 26, 0.55);
        r["Glow30"] = Glow(Shadow, 30, 0.55);
        r["Glow30b"] = Glow(Shadow, 30, 0.5);
        r["Glow34"] = Glow(Shadow, 34, 0.55);
        r["Glow40"] = Glow(Shadow, 40, 0.55);
        r["Glow46"] = Glow(Shadow, 46, 1);

        r["AccentLightColor"] = TileLight;
        r["AccentDarkColor"] = TileDark;
        r["IntroPaleColor"] = IntroPale;
        r["RingMidColor"] = Alpha(Shadow, 0x80);
        r["IntroEndColor"] = Alpha(IntroEnd, 0);
        r["PanelTopColor"] = Alpha(TileLight, 0x1C);
        r["PanelBottomColor"] = Alpha(Word[2], 0x08);

        r["Base0Color"] = Palette.Base0;
        r["Base1Color"] = Palette.Base1;
        r["Base2Color"] = Palette.Base2;
        r["Glow1Color"] = Alpha(Palette.Glow1, Palette.Glow1Alpha);
        r["Glow2Color"] = Alpha(Palette.Glow2, Palette.Glow2Alpha);

        r["Pill"] = Fix(new LinearGradientBrush(PillTop, PillBottom, new Point(0, 0), new Point(0, 1)));
        r["PillLight"] = Solid(PillLight);
        r["PillLightFade"] = Solid(Alpha(PillLight, 0x88));
        r["PillGlow"] = Glow(PillShadow, 26, 0.55);
        r["BarPanel"] = Solid(Alpha(Panel, 0xF0));
    }
}
