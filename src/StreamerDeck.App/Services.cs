using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using StreamerDeck.Core;

namespace StreamerDeck.App;

/// <summary>The configured streaming client (Punktfunk, Moonlight, Parsec or custom), as the agent uses it.</summary>
public static class Client
{
    public static ClientSettings Settings { get; set; } = new();

    public static string Name => StreamClients.DisplayName(Settings.Client);
    /// <summary>What the host chip and texts call the host.</summary>
    public static string HostLabel => Settings.Host.Length > 0 ? Settings.Host : "host";

    /// <summary>A stream is running (command lines come from WMI, and only when a candidate process exists).</summary>
    public static bool Streaming() => StreamClients.IsStreaming(Settings, CommandLines);

    static IReadOnlyList<string> CommandLines(string name)
    {
        if (Process.GetProcessesByName(name).Length == 0) return [];
        try
        {
            var list = new List<string>();
            using var q = new ManagementObjectSearcher($"SELECT CommandLine FROM Win32_Process WHERE Name='{name.Replace("'", "")}.exe'");
            foreach (ManagementObject o in q.Get()) list.Add(o["CommandLine"] as string ?? "");
            return list;
        }
        catch { return [name]; }
    }

    /// <summary>Ends the stream on this PC by stopping the client's stream process.</summary>
    public static void StopStream()
    {
        foreach (var n in StreamClients.StreamProcesses(Settings))
            foreach (var p in Process.GetProcessesByName(n))
                try { p.Kill(); } catch (Exception ex) { Log.Warn("client", "stop stream failed", ("process", n), ("error", ex.Message)); }
    }

    /// <summary>Closes the client's programs (a window, or a command such as a list still running), killing what does not close in 3 s. Blocks.</summary>
    public static void CloseClient()
    {
        foreach (var n in StreamClients.StreamProcesses(Settings))
            foreach (var p in Process.GetProcessesByName(n))
                try { if (!p.CloseMainWindow() || !p.WaitForExit(3000)) p.Kill(); }
                catch (Exception ex) { Log.Warn("client", "close failed", ("process", n), ("error", ex.Message)); }
    }

    /// <summary>Starts the stream. Punktfunk and Moonlight wake a sleeping host themselves. False when it could not be started.</summary>
    public static bool Launch() => StreamClients.Start(StreamClients.Launch(Settings), "launch the stream");

    /// <summary>Exit code of the client's reachability command (0 = reachable); -1 when the client is missing or times out, -2 when the client has no check.</summary>
    public static async Task<int> ReachableAsync(TimeSpan timeout)
    {
        var cmd = StreamClients.ReachableCommand(Settings);
        return cmd == null ? -2 : await RunAsync(cmd, timeout);
    }

    /// <summary>Runs a client command and waits. Exit code; -1 when the program is missing or the time runs out, -3 when cancelled.</summary>
    public static async Task<int> RunAsync(StreamClients.Command cmd, TimeSpan timeout, CancellationToken ct = default) =>
        (await RunOutputAsync(cmd, timeout, ct)).Code;

    /// <summary>Like <see cref="RunAsync"/>, with what the command printed on stdout.</summary>
    public static async Task<(int Code, string Output)> RunOutputAsync(StreamClients.Command cmd, TimeSpan timeout, CancellationToken ct = default)
    {
        if (!File.Exists(cmd.Exe)) return (-1, "");
        var psi = new ProcessStartInfo(cmd.Exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in cmd.Args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        // Both pipes are drained while the process runs, or a chatty command blocks on a full pipe.
        var output = p.StandardOutput.ReadToEndAsync();
        _ = p.StandardError.ReadToEndAsync();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try { await p.WaitForExitAsync(cts.Token); return (p.ExitCode, await output); }
        catch (OperationCanceledException) { try { p.Kill(true); } catch { } return (ct.IsCancellationRequested ? -3 : -1, ""); }
    }
}

/// <summary>Brings an existing window forward even though the agent isn't the foreground app.</summary>
public static class ForegroundWindow
{
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);

    public static IntPtr Current => GetForegroundWindow();

    /// <summary>
    /// Windows only lets the foreground app hand focus away. Attaching to the foreground thread's input usually makes the
    /// request allowed; if not, a zero-distance mouse move (no visible effect, nothing a stream would forward as a key)
    /// counts as our own input and unlocks it.
    /// </summary>
    public static bool Force(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        if (IsIconic(hwnd)) ShowWindow(hwnd, 9); // SW_RESTORE
        if (GetForegroundWindow() == hwnd) return true;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (attempt == 1) mouse_event(0x1 /* MOVE */, 0, 0, 0, UIntPtr.Zero);
            var fg = GetForegroundWindow();
            uint fgThread = GetWindowThreadProcessId(fg, out _), me = GetCurrentThreadId();
            bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
            try
            {
                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
            }
            finally { if (attached) AttachThreadInput(me, fgThread, false); }
            if (GetForegroundWindow() == hwnd) return true;
        }
        return false;
    }
}
