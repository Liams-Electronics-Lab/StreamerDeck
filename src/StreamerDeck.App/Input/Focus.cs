using Key = System.Windows.Input.Key;

namespace StreamerDeck.App.Input;

/// <summary>What the person asked for, whichever device it came from.</summary>
public enum Cmd { Up, Down, Left, Right, Select, Back }

public static class Commands
{
    /// <summary>Controller events as commands: dpad and left stick move, A selects, B backs out. Other buttons are not navigation.</summary>
    public static Cmd? From(GestureEvent e) => e switch
    {
        Navigate n => n.Direction switch { Nav.Up => Cmd.Up, Nav.Down => Cmd.Down, Nav.Left => Cmd.Left, _ => Cmd.Right },
        Pressed { Button: Pad.A } => Cmd.Select,
        Pressed { Button: Pad.B } => Cmd.Back,
        _ => null,
    };

    /// <summary>Keyboard as commands: arrows move, Enter selects, Escape and Backspace back out.</summary>
    public static Cmd? From(Key key) => key switch
    {
        Key.Up => Cmd.Up, Key.Down => Cmd.Down, Key.Left => Cmd.Left, Key.Right => Cmd.Right,
        Key.Enter => Cmd.Select,
        Key.Escape or Key.Back => Cmd.Back,
        _ => null,
    };

    public static Nav? AsNav(this Cmd c) => c switch { Cmd.Up => Nav.Up, Cmd.Down => Nav.Down, Cmd.Left => Nav.Left, Cmd.Right => Nav.Right, _ => null };
}

/// <summary>
/// Focus position over rows of items. A list is rows of one, a tile grid is rows of N with a shorter last row, the
/// keyboard is rows of keys of different widths. Moving up or down goes to the item whose center is nearest the center
/// the person was at, so a short row or a wide key does not lose their place.
/// </summary>
public sealed class FocusGrid
{
    readonly double[][] _width, _start;
    double _want;

    /// <summary>Up from the first row goes to the last and the reverse. Off lets the caller move focus out of the grid.</summary>
    public bool WrapRows { get; init; } = true;
    public bool WrapCols { get; init; }

    public int Row { get; private set; }
    public int Col { get; private set; }
    public int Count => _width.Sum(r => r.Length);

    public FocusGrid(params int[] rowLengths) : this(rowLengths.Select(n => Enumerable.Repeat(1.0, n).ToArray()).ToArray()) { }

    /// <summary>Rows of items with their widths in any common unit.</summary>
    public FocusGrid(double[][] widths)
    {
        _width = widths;
        _start = widths.Select(r => r.Select((_, i) => r.Take(i).Sum()).ToArray()).ToArray();
    }

    public static FocusGrid List(int count, bool wrap = true) => new(Enumerable.Repeat(1, count).ToArray()) { WrapRows = wrap };

    public static FocusGrid Columns(int count, int cols, bool wrap = true) =>
        new(Enumerable.Range(0, (count + cols - 1) / cols).Select(r => Math.Min(cols, count - r * cols)).ToArray()) { WrapRows = wrap };

    double Center(int row, int col) => _start[row][col] + _width[row][col] / 2;

    /// <summary>Position counted row by row from 0.</summary>
    public int Index
    {
        get => _width.Take(Row).Sum(r => r.Length) + Col;
        set
        {
            if (_width.Length == 0) return;
            var i = Math.Clamp(value, 0, Count - 1);
            Row = 0;
            while (Row < _width.Length - 1 && i >= _width[Row].Length) i -= _width[Row++].Length;
            Col = i;
            _want = Center(Row, Col);
        }
    }

    /// <summary>Moves focus one step. Returns false when it stayed put, so the caller can treat the edge as the way out.</summary>
    public bool Move(Nav nav)
    {
        if (_width.Length == 0) return false;
        var (row, col) = (Row, Col);
        switch (nav)
        {
            case Nav.Up or Nav.Down:
                var r = Row + (nav == Nav.Up ? -1 : 1);
                if (r < 0 || r >= _width.Length)
                {
                    if (!WrapRows) return false;
                    r = (r + _width.Length) % _width.Length;
                }
                Row = r;
                Col = Enumerable.Range(0, _width[r].Length).MinBy(k => Math.Abs(Center(r, k) - _want));
                break;
            default:
                var c = Col + (nav == Nav.Left ? -1 : 1);
                if (c < 0 || c >= _width[Row].Length)
                {
                    if (!WrapCols) return false;
                    c = (c + _width[Row].Length) % _width[Row].Length;
                }
                Col = c;
                _want = Center(Row, Col);
                break;
        }
        return (Row, Col) != (row, col);
    }
}
