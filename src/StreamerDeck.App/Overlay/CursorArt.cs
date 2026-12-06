using System.Buffers.Binary;
using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using StreamerDeck.Core;

namespace StreamerDeck.App.Overlay;

/// <summary>
/// Builds the StreamerDeck mouse cursor in any colour and size from the bundled yellow arrow (xxl cursor set, public domain): a
/// 100 pixel, 32 bit .cur with a black outline. The yellow of each pixel says how much of the new colour it takes, so the outline
/// stays black and the shaded edge stays darker. Recoloured to one of the set's own colours it matches that file within rounding.
/// </summary>
public static class CursorArt
{
    public static readonly int[] Sizes = [32, 48, 64, 100];
    public const int DefaultSize = 64;
    const int DirSize = 22, DibSize = 40;

    /// <summary>The nearest size that is offered.</summary>
    public static int CleanSize(int n) => Sizes.MinBy(s => Math.Abs(s - n));

    /// <summary>Reads a 32 bit .cur and returns it in <paramref name="colour"/> at <paramref name="size"/> pixels square.</summary>
    public static byte[] Make(byte[] src, Color colour, int size)
    {
        if (src.Length < DirSize + DibSize || BinaryPrimitives.ReadUInt16LittleEndian(src.AsSpan(2)) != 2)
            throw new InvalidDataException("not a cursor file");
        var at = (int)BinaryPrimitives.ReadUInt32LittleEndian(src.AsSpan(18));
        var w = BinaryPrimitives.ReadInt32LittleEndian(src.AsSpan(at + 4));
        var h = BinaryPrimitives.ReadInt32LittleEndian(src.AsSpan(at + 8)) / 2;
        if (BinaryPrimitives.ReadUInt16LittleEndian(src.AsSpan(at + 14)) != 32 || w < 1 || h < 1 || src.Length < at + DibSize + w * h * 4)
            throw new InvalidDataException("cursor is not 32 bit");
        var hot = (BinaryPrimitives.ReadUInt16LittleEndian(src.AsSpan(10)), BinaryPrimitives.ReadUInt16LittleEndian(src.AsSpan(12)));

        // Premultiplied colour and alpha per source pixel, top row first, so scaling does not bleed the outline into clear pixels.
        var pix = new double[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var i = at + DibSize + ((h - 1 - y) * w + x) * 4;
                double a = src[i + 3] / 255.0, t = Math.Min(1, (src[i + 2] + src[i + 1]) / 510.0);
                var o = (y * w + x) * 4;
                pix[o] = colour.R * t * a;
                pix[o + 1] = colour.G * t * a;
                pix[o + 2] = colour.B * t * a;
                pix[o + 3] = 255 * a;
            }

        var mask = (size + 31) / 32 * 4;
        var res = new byte[DirSize + DibSize + size * size * 4 + mask * size];
        var d = res.AsSpan();
        BinaryPrimitives.WriteUInt16LittleEndian(d[2..], 2);
        BinaryPrimitives.WriteUInt16LittleEndian(d[4..], 1);
        d[6] = (byte)(size == 256 ? 0 : size);
        d[7] = d[6];
        BinaryPrimitives.WriteUInt16LittleEndian(d[10..], (ushort)(hot.Item1 * size / w));
        BinaryPrimitives.WriteUInt16LittleEndian(d[12..], (ushort)(hot.Item2 * size / h));
        BinaryPrimitives.WriteUInt32LittleEndian(d[14..], (uint)(res.Length - DirSize));
        BinaryPrimitives.WriteUInt32LittleEndian(d[18..], DirSize);
        var b = d[DirSize..];
        BinaryPrimitives.WriteUInt32LittleEndian(b, DibSize);
        BinaryPrimitives.WriteInt32LittleEndian(b[4..], size);
        BinaryPrimitives.WriteInt32LittleEndian(b[8..], size * 2);
        BinaryPrimitives.WriteUInt16LittleEndian(b[12..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(b[14..], 32);
        BinaryPrimitives.WriteUInt32LittleEndian(b[20..], (uint)(size * size * 4 + mask * size));

        // Area average: each target pixel takes the part of every source pixel that it covers.
        double sx = (double)w / size, sy = (double)h / size;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                double x0 = x * sx, x1 = x0 + sx, y0 = y * sy, y1 = y0 + sy, sum = 0, r = 0, g = 0, bl = 0, al = 0;
                for (int j = (int)y0; j < Math.Min(h, (int)Math.Ceiling(y1)); j++)
                    for (int k = (int)x0; k < Math.Min(w, (int)Math.Ceiling(x1)); k++)
                    {
                        var f = (Math.Min(x1, k + 1) - Math.Max(x0, k)) * (Math.Min(y1, j + 1) - Math.Max(y0, j));
                        var o = (j * w + k) * 4;
                        r += pix[o] * f; g += pix[o + 1] * f; bl += pix[o + 2] * f; al += pix[o + 3] * f; sum += f;
                    }
                // Un-premultiply: a .cur holds straight colour and a separate alpha.
                var q = DirSize + DibSize + ((size - 1 - y) * size + x) * 4;
                var u = al > 0 ? 255 / al : 0;
                res[q] = Clip(bl * u);
                res[q + 1] = Clip(g * u);
                res[q + 2] = Clip(r * u);
                res[q + 3] = Clip(sum > 0 ? al / sum : 0);
            }
        return res;
    }

    static byte Clip(double v) => (byte)Math.Clamp((int)Math.Round(v), 0, 255);

    /// <summary>Goes back to the Windows cursor: <see cref="Current"/> is null, which windows show as the system arrow.</summary>
    public static void UseSystem()
    {
        _current = null;
        _key = default;
    }

    static byte[]? _source;
    static (Color, int) _key;
    static Cursor? _current;

    /// <summary>The cursor set by <see cref="Use"/>, or null before that. Windows made later take it in at once.</summary>
    public static Cursor? Current => _current;

    /// <summary>Builds the bundled arrow in this colour and size and makes it the current cursor. False when the file cannot be read.</summary>
    public static bool Use(Color colour, int size)
    {
        size = CleanSize(size);
        if (_current != null && _key == (colour, size)) return true;
        try
        {
            _source ??= Load();
            _current = new Cursor(new MemoryStream(Make(_source, colour, size)));
            _key = (colour, size);
            return true;
        }
        catch (Exception err)
        {
            Log.Warn("cursor", "cannot build", ("error", err.Message));
            return false;
        }
    }

    static byte[] Load()
    {
        var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/Cursor/arrow.cur"))
                  ?? throw new FileNotFoundException("arrow.cur");
        using var s = res.Stream;
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }
}
