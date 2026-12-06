using System.Runtime.InteropServices;
using System.Windows.Interop;
using StreamerDeck.Core;

namespace StreamerDeck.App.Input;

/// <summary>
/// Shift+Home from any window. Ctrl cannot be part of it: Moonlight grabs the keyboard while a stream has the focus
/// (SDL's low level hook takes Ctrl, Alt, Win, Tab and Esc before any other program sees them), so a combination with Ctrl
/// never arrives during a stream. Two paths feed the same event: RegisterHotKey (the combination is not passed on to the
/// focused window, so the host never sees it) and raw keyboard input as a fallback if the registration is refused. Raw
/// input is read in the background and does not consume the key.
/// </summary>
public sealed class HotKey : IDisposable
{
    const int WM_HOTKEY = 0x0312, WM_INPUT = 0x00FF;
    const uint MOD_SHIFT = 0x0004, MOD_NOREPEAT = 0x4000;
    const uint VK_SHIFT = 0x10, VK_HOME = 0x24;
    const uint RID_INPUT = 0x10000003, RIDEV_INPUTSINK = 0x100;
    const int Id = 1, RIM_TYPEKEYBOARD = 1, RI_KEY_BREAK = 1;

    readonly HwndSource? _window;
    bool _shift, _home;
    long _firedAt;
    int _logged;

    public event Action? Pressed;

    public HotKey()
    {
        try
        {
            var p = new HwndSourceParameters("StreamerDeck.HotKey") { Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) /* HWND_MESSAGE */ };
            _window = new HwndSource(p);
            _window.AddHook(Hook);
            var reg = RegisterHotKey(_window.Handle, Id, MOD_SHIFT | MOD_NOREPEAT, VK_HOME);
            var err = reg ? 0 : Marshal.GetLastWin32Error();
            var kb = new[] { new RAWINPUTDEVICE { UsagePage = 1, Usage = 6, Flags = RIDEV_INPUTSINK, Target = _window.Handle } };
            var raw = RegisterRawInputDevices(kb, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
            Log.Info("input", "hotkey ready", ("registered", reg), ("win32", err), ("raw", raw));
        }
        catch (Exception ex) { Log.Warn("input", "hotkey unavailable", ("error", ex.Message)); }
    }

    IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == Id) { handled = true; Fire("hotkey"); }
        else if (msg == WM_INPUT)
        {
            try { OnRaw(lParam); } catch (Exception ex) { Log.Warn("input", "hotkey raw input error", ("error", ex.Message)); }
        }
        return IntPtr.Zero;
    }

    void OnRaw(IntPtr raw)
    {
        var head = IntPtr.Size == 8 ? 24 : 16;
        uint size = 0;
        GetRawInputData(raw, RID_INPUT, IntPtr.Zero, ref size, (uint)head);
        if (size < head + 16) return;
        var buf = Marshal.AllocHGlobal((int)size);
        try
        {
            if (GetRawInputData(raw, RID_INPUT, buf, ref size, (uint)head) != size) return;
            if (Marshal.ReadInt32(buf, 0) != RIM_TYPEKEYBOARD) return;
            var up = (Marshal.ReadInt16(buf, head + 2) & RI_KEY_BREAK) != 0;
            var vk = (uint)(ushort)Marshal.ReadInt16(buf, head + 6);
            bool was;
            switch (vk)
            {
                case VK_SHIFT: was = _shift; _shift = !up; break;
                case VK_HOME:
                    was = _home;
                    _home = !up;
                    // Key repeat sends more presses; only the first one counts.
                    if (!up && !was && _shift) Fire("raw");
                    break;
                default: return;
            }
            // Which keys reach this window and in what order; key repeat is skipped so a held key does not use up the cap.
            if (!up && was) return;
            if (_logged++ < 300) Log.Info("input", "hotkey key", ("vk", vk), ("up", up), ("shift", _shift), ("home", _home));
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    // Both paths see one key press; the second is dropped.
    void Fire(string via)
    {
        var now = Environment.TickCount64;
        if (now - _firedAt < 500) return;
        _firedAt = now;
        Log.Info("input", "hotkey pressed", ("via", via));
        Pressed?.Invoke();
    }

    public void Dispose()
    {
        if (_window == null) return;
        UnregisterHotKey(_window.Handle, Id);
        _window.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RAWINPUTDEVICE { public ushort UsagePage; public ushort Usage; public uint Flags; public IntPtr Target; }

    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices([In] RAWINPUTDEVICE[] devs, uint n, uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr raw, uint cmd, IntPtr data, ref uint size, uint header);
}
