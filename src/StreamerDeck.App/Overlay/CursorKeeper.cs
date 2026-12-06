using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace StreamerDeck.App.Overlay;

/// <summary>
/// Gives one window the StreamerDeck cursor and, where <see cref="HideWhenIdle"/> says so, hides it while the mouse is still and
/// when the controller or keyboard is used. Moving the mouse brings it back. Only windows of this app are touched, so the system
/// cursor is what shows whenever none of them is up.
/// </summary>
public sealed class CursorKeeper
{
    public const int IdleMs = 3000;

    readonly Window _win;
    readonly DispatcherTimer _idle;
    Cursor _cursor = Cursors.Arrow;
    Point _last;

    /// <summary>True while the cursor should go away after a still moment: the home screen with no stream, the connecting page.</summary>
    public Func<bool> HideWhenIdle { get; set; } = () => false;
    public bool Hidden { get; private set; }

    public CursorKeeper(Window win)
    {
        _win = win;
        _idle = new DispatcherTimer(DispatcherPriority.Background, win.Dispatcher) { Interval = TimeSpan.FromMilliseconds(IdleMs) };
        _idle.Tick += (_, _) => Away();
        // Hiding the cursor can raise a mouse move without any movement, so only a changed position counts.
        win.PreviewMouseMove += (_, e) =>
        {
            var p = e.GetPosition(win);
            if (p == _last) return;
            _last = p;
            Show();
        };
        win.IsVisibleChanged += (_, _) =>
        {
            if (win.IsVisible) Show(); else _idle.Stop();
        };
        Set(CursorArt.Current);
    }

    /// <summary>Takes a new cursor; null gives the system arrow.</summary>
    public void Set(Cursor? cursor)
    {
        _cursor = cursor ?? Cursors.Arrow;
        if (!Hidden) _win.Cursor = _cursor;
    }

    /// <summary>Shows the cursor and starts the wait for it to go away again.</summary>
    public void Show()
    {
        Hidden = false;
        _win.Cursor = _cursor;
        _idle.Stop();
        if (HideWhenIdle()) _idle.Start();
    }

    /// <summary>Hides the cursor now, if this window hides it. The controller and keyboard call this.</summary>
    public void Away()
    {
        _idle.Stop();
        if (!HideWhenIdle()) return;
        Hidden = true;
        _win.Cursor = Cursors.None;
    }
}
