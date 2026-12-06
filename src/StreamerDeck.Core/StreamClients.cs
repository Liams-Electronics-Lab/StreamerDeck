using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace StreamerDeck.Core;

/// <summary>The streaming client settings the agent uses (a subset of the agent's settings file).</summary>
public sealed record ClientSettings
{
    /// <summary>punktfunk, moonlight, parsec or custom.</summary>
    public string Client { get; init; } = "punktfunk";
    /// <summary>The host to stream from: a saved host name/address (Punktfunk, Moonlight) or a peer id (Parsec).</summary>
    public string Host { get; init; } = "";
    /// <summary>bigpicture, desktop, or the name of an app on the host (Moonlight).</summary>
    public string App { get; init; } = "bigpicture";
    public string CustomLaunch { get; init; } = "";
    /// <summary>Custom client: the process name that means "a stream is running".</summary>
    public string CustomProcess { get; init; } = "";
    /// <summary>Custom client: the command that closes what was streamed on the host.</summary>
    public string CustomEnd { get; init; } = "";
    /// <summary>When a stream ends, close what it launched on the host (e.g. leave Steam Big Picture).</summary>
    public bool ExitAppOnDisconnect { get; init; } = true;
    /// <summary>When a stream ends, put the host to sleep.</summary>
    public bool SleepHostOnDisconnect { get; init; }
    /// <summary>windows or linux: picks the default sleep command run on the host over SSH.</summary>
    public string HostOs { get; init; } = "windows";
    /// <summary>Overrides the default host-sleep command (empty = ssh HOST with the default for HostOs).</summary>
    public string HostSleepCommand { get; init; } = "";
    /// <summary>Moonlight stream quality. Empty or 0 leaves the choice to Moonlight.</summary>
    public string Resolution { get; init; } = "";
    public int Fps { get; init; }
    /// <summary>Kbps.</summary>
    public int Bitrate { get; init; }
    public string Codec { get; init; } = "";
    /// <summary>Moonlight's capture of system key combos: always, fullscreen or never. Empty leaves it to Moonlight's own setting.</summary>
    public string CaptureKeys { get; init; } = "";
}

/// <summary>Where the settings and logs live, and a way to change single keys without knowing the whole file.</summary>
public static class UserSettingsFile
{
    // Beside the exe so the folder is portable; an installed copy (installed.txt) cannot write to Program Files.
    // BaseDirectory is the exe folder for a single file publish too.
    public static string Dir => File.Exists(Path.Combine(AppContext.BaseDirectory, "installed.txt"))
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StreamerDeck")
        : Path.Combine(AppContext.BaseDirectory, "data");

    public static string PathFor(string fileName = "agent.json") => Path.Combine(Dir, fileName);

    public static JsonObject Read(string fileName = "agent.json")
    {
        try { if (File.Exists(PathFor(fileName))) return JsonNode.Parse(File.ReadAllText(PathFor(fileName))) as JsonObject ?? new(); }
        catch { }
        return new JsonObject();
    }

    public static void Write(JsonObject o, string fileName = "agent.json")
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(PathFor(fileName), o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    public static ClientSettings ReadClient(string fileName = "agent.json")
    {
        var o = Read(fileName);
        string S(string k, string d) => o[k]?.GetValue<string>() is { } v ? v : d;
        return new ClientSettings
        {
            Client = S("Client", "punktfunk"), Host = S("Host", ""), App = S("App", "bigpicture"),
            CustomLaunch = S("CustomLaunch", ""), CustomProcess = S("CustomProcess", ""),
            CustomEnd = S("CustomEnd", ""), HostOs = S("HostOs", "windows"), HostSleepCommand = S("HostSleepCommand", ""),
            ExitAppOnDisconnect = o["ExitAppOnDisconnect"]?.GetValue<bool>() ?? true,
            SleepHostOnDisconnect = o["SleepHostOnDisconnect"]?.GetValue<bool>() ?? false,
            Resolution = StreamClients.CleanResolution(S("Resolution", "")), Fps = StreamClients.CleanFps(o["Fps"]?.GetValue<int>() ?? 0),
            Bitrate = StreamClients.CleanBitrate(o["Bitrate"]?.GetValue<int>() ?? 0), Codec = StreamClients.CleanCodec(S("Codec", "")),
            CaptureKeys = StreamClients.CleanCaptureKeys(S("CaptureKeys", "")),
        };
    }
}

/// <summary>
/// The streaming clients StreamerDeck can drive: how to start a stream, how to tell one is running, whether the client is
/// installed, and which hosts it already knows.
/// </summary>
public static class StreamClients
{
    public static readonly string[] Ids = ["punktfunk", "moonlight", "parsec", "custom"];

    public static string DisplayName(string id) => id switch
    {
        "punktfunk" => "Punktfunk", "moonlight" => "Moonlight", "parsec" => "Parsec", "custom" => "Custom", _ => id,
    };

    public static string AppName(string app) => app switch { "desktop" => "Desktop", "bigpicture" or "" => "Steam Big Picture", _ => app };

    /// <summary>The setting value for an app name from the host's list: the two built in apps keep their short ids.</summary>
    public static string AppId(string name) => name switch { "Desktop" => "desktop", "Steam Big Picture" => "bigpicture", _ => name };

    public sealed record Command(string Exe, IReadOnlyList<string> Args)
    {
        public override string ToString() => Exe + (Args.Count > 0 ? " " + string.Join(" ", Args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a)) : "");
    }

    static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    static string ProgramFiles => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static string PunktfunkDir => Path.Combine(LocalAppData, "Programs", "Punktfunk");

    /// <summary>Where Moonlight's installer puts the program on Windows.</summary>
    public static string MoonlightPath => Path.Combine(ProgramFiles, "Moonlight Game Streaming", "Moonlight.exe");

    public const string MoonlightWingetId = "MoonlightGameStreamingProject.Moonlight";

    /// <summary>winget is an app execution alias in the user's WindowsApps folder.</summary>
    public static string WingetPath => Path.Combine(LocalAppData, "Microsoft", "WindowsApps", "winget.exe");

    public static string[] WingetListArgs(string id) => ["list", "--id", id, "--exact", "--accept-source-agreements"];

    /// <summary>Moonlight's installer is machine wide, so Windows raises one UAC prompt.</summary>
    public static string[] WingetInstallArgs(string id) => ["install", "--id", id, "--exact", "--silent", "--accept-package-agreements", "--accept-source-agreements"];

    /// <summary>True when the output of `winget list --id ID --exact` names the package.</summary>
    public static bool WingetListHas(string output, string id) =>
        output.Split('\n').Any(l => l.Contains(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Moonlight on Linux is often the Flatpak.</summary>
    static Command Moonlight(params string[] args)
    {
        if (OperatingSystem.IsWindows()) return new(MoonlightPath, args);
        if (OnPath("moonlight")) return new("moonlight", args);
        return new("flatpak", ["run", "com.moonlight_stream.Moonlight", .. args]);
    }

    /// <summary>Starts a stream of the configured app from the configured host.</summary>
    public static Command? Launch(ClientSettings s) => s.Client switch
    {
        "punktfunk" => new(OperatingSystem.IsWindows() ? Path.Combine(PunktfunkDir, "punktfunk.exe") : "punktfunk",
            ["launch", .. (s.Host.Length > 0 ? new[] { s.Host } : []), .. (s.App == "desktop" ? Array.Empty<string>() : ["--game", "steam:big-picture"]), "--fullscreen"]),
        "moonlight" => s.Host.Length == 0 ? null : Moonlight(["stream", s.Host, AppName(s.App), .. QualityArgs(s)]),
        "parsec" => s.Host.Length == 0 ? null : OperatingSystem.IsWindows()
            ? new(Path.Combine(ProgramFiles, "Parsec", "parsecd.exe"), [$"peer_id={s.Host}"])
            : new("parsecd", [$"peer_id={s.Host}"]),
        "custom" => Split(s.CustomLaunch),
        _ => null,
    };

    public static readonly string[] Codecs = ["H.264", "HEVC", "AV1"];
    public static readonly string[] CaptureModes = ["always", "fullscreen", "never"];

    /// <summary>WIDTHxHEIGHT, or empty for anything else.</summary>
    public static string CleanResolution(string v)
    {
        var p = v.Trim().Split('x');
        return p.Length == 2 && int.TryParse(p[0], out var w) && int.TryParse(p[1], out var h) && w is >= 320 and <= 7680 && h is >= 240 and <= 4320
            ? $"{w}x{h}" : "";
    }

    public static int CleanFps(int n) => n <= 0 ? 0 : Math.Clamp(n, 10, 240);

    public static int CleanBitrate(int kbps) => kbps <= 0 ? 0 : Math.Clamp(kbps, 500, 500000);

    public static string CleanCodec(string v) => Codecs.FirstOrDefault(c => c.Equals(v.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "";

    public static string CleanCaptureKeys(string v) => CaptureModes.FirstOrDefault(c => c.Equals(v.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "";

    /// <summary>Moonlight's quality options for the values that are set. The flag names are Moonlight's (moonlight-qt) and must match the installed version.</summary>
    static List<string> QualityArgs(ClientSettings s)
    {
        var a = new List<string>();
        if (CleanResolution(s.Resolution) is { Length: > 0 } r) a.AddRange(["--resolution", r]);
        if (CleanFps(s.Fps) is > 0 and var f) a.AddRange(["--fps", f.ToString()]);
        if (CleanBitrate(s.Bitrate) is > 0 and var b) a.AddRange(["--bitrate", b.ToString()]);
        if (CleanCodec(s.Codec) is { Length: > 0 } c) a.AddRange(["--video-codec", c]);
        if (CleanCaptureKeys(s.CaptureKeys) is { Length: > 0 } k) a.AddRange(["--capture-system-keys", k]);
        return a;
    }

    /// <summary>
    /// Closes what the stream launched on the host (Steam Big Picture), so the host's desktop isn't left in it. Punktfunk
    /// ends only the title this device launched; Moonlight quits the running app (Sunshine runs its undo command).
    /// </summary>
    public static Command? EndCommand(ClientSettings s) => s.Client switch
    {
        "punktfunk" when s.App != "desktop" => new(OperatingSystem.IsWindows() ? Path.Combine(PunktfunkDir, "punktfunk.exe") : "punktfunk",
            ["end-game", .. (s.Host.Length > 0 ? new[] { s.Host } : []), "--game", "steam:big-picture"]),
        "moonlight" when s.Host.Length > 0 => Moonlight("quit", s.Host),
        "custom" => Split(s.CustomEnd),
        _ => null,
    };

    /// <summary>
    /// Exits 0 when the host answers. Moonlight has no ping command, so `list` stands in: it also fails when the host is not
    /// paired. Parsec and custom clients have no check.
    /// </summary>
    public static Command? ReachableCommand(ClientSettings s) => s.Client switch
    {
        "punktfunk" => new(OperatingSystem.IsWindows() ? Path.Combine(PunktfunkDir, "punktfunk.exe") : "punktfunk",
            ["reachable", .. (s.Host.Length > 0 ? new[] { s.Host } : [])]),
        "moonlight" when s.Host.Length > 0 => Moonlight("list", s.Host),
        _ => null,
    };

    /// <summary>Lists the apps the host shares. Moonlight only.</summary>
    public static Command? ListCommand(ClientSettings s) =>
        s.Client == "moonlight" && s.Host.Length > 0 ? Moonlight("list", s.Host) : null;

    /// <summary>
    /// The app names in the output of Moonlight's `list`: one per line, after status lines such as "Searching for host...".
    /// </summary>
    public static List<string> ParseAppList(string output) =>
        output.Split('\n').Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.EndsWith("...") && !ListNoise.Any(p => l.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
            .Distinct().ToList();

    // The Qt prefixes are log lines Moonlight prints when it is given a host name (seen on 6.x: "qt.core.qobject.connect: ...", "QMutex: destroying locked mutex").
    static readonly string[] ListNoise = ["Searching for", "Connecting to", "Loading apps", "Warning:", "Error:", "Failed to", "qt.", "QMutex:", "QObject::", "QThread:", "QSocketNotifier:", "QWindow::", "QPainter::"];

    /// <summary>
    /// Moonlight's pairing command with a PIN StreamerDeck chose; the person enters the same PIN on the host's web page.
    /// Other clients pair in their own app.
    /// </summary>
    public static Command? PairCommand(ClientSettings s, string pin) =>
        s.Client == "moonlight" && s.Host.Length > 0 ? Moonlight("pair", s.Host, "--pin", pin) : null;

    public static string NewPin() => System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000).ToString("D4");

    /// <summary>Default commands that put a host to sleep when run on it.</summary>
    public const string WindowsHostSleep = "rundll32.exe powrprof.dll,SetSuspendState 0,1,0";
    public const string LinuxHostSleep = "systemctl suspend";

    /// <summary>
    /// Puts the host to sleep: the configured command, or `ssh HOST "sleep command"` (needs SSH key login to the host; on a
    /// Windows host, turn hibernation off with `powercfg /h off` so SetSuspendState sleeps instead of hibernating).
    /// </summary>
    public static Command? HostSleep(ClientSettings s)
    {
        if (s.HostSleepCommand.Length > 0) return Split(s.HostSleepCommand);
        if (s.Host.Length == 0) return null;
        var remote = s.HostOs == "linux" ? LinuxHostSleep : WindowsHostSleep;
        return new("ssh", ["-o", "BatchMode=yes", "-o", "ConnectTimeout=8", s.Host, remote]);
    }

    /// <summary>True when the command runs the ssh client found on PATH.</summary>
    public static bool UsesSsh(Command c) =>
        c.Exe.Equals("ssh", StringComparison.OrdinalIgnoreCase) || c.Exe.Equals("ssh.exe", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when this PC's ssh client matters: the stream end puts the host to sleep with it, or a host power action has run
    /// it before (<paramref name="used"/>).
    /// </summary>
    public static bool NeedsSsh(ClientSettings s, bool used) => used || s.SleepHostOnDisconnect && HostSleep(s) is { } c && UsesSsh(c);

    public const string WindowsHostShutdown = "shutdown /s /t 0";
    public const string LinuxHostShutdown = "systemctl poweroff";

    /// <summary>Shuts the host down: `ssh HOST "shutdown command"` for the host's OS (needs SSH key login, like the sleep command).</summary>
    public static Command? HostShutdown(ClientSettings s)
    {
        if (s.Host.Length == 0) return null;
        var remote = s.HostOs == "linux" ? LinuxHostShutdown : WindowsHostShutdown;
        return new("ssh", ["-o", "BatchMode=yes", "-o", "ConnectTimeout=8", s.Host, remote]);
    }

    /// <summary>Where each client's program is installed on Windows. Null for the Custom client, which has no fixed program.</summary>
    public static string? ProgramPath(string client) => client switch
    {
        "punktfunk" => Path.Combine(PunktfunkDir, "punktfunk-console.exe"),
        "moonlight" => MoonlightPath,
        "parsec" => Path.Combine(ProgramFiles, "Parsec", "parsecd.exe"),
        _ => null,
    };

    /// <summary>True when the client can be offered: its program is present, or it is the Custom client.</summary>
    public static bool IsInstalled(string client) => client == "custom" || ProgramPath(client) is { } p && File.Exists(p);

    /// <summary>Process names (without .exe) to stop to end a running stream on this PC. Parsec has no stream of its own to stop.</summary>
    public static string[] StreamProcesses(ClientSettings s) => s.Client switch
    {
        "punktfunk" => ["punktfunk-session"],
        "moonlight" => ["Moonlight", "moonlight"],
        "custom" => s.CustomProcess.Length > 0 ? [s.CustomProcess] : [],
        _ => [],
    };

    /// <summary>
    /// True when a stream is running. <paramref name="commandLines"/> returns the command lines of processes with a
    /// given name (WMI on Windows, /proc on Linux), so it is only asked for when a candidate process exists.
    /// </summary>
    public static bool IsStreaming(ClientSettings s, Func<string, IReadOnlyList<string>> commandLines) => s.Client switch
    {
        "punktfunk" => commandLines("punktfunk-session").Any(c => c.Contains("--connect", StringComparison.OrdinalIgnoreCase)),
        "moonlight" => commandLines(OperatingSystem.IsWindows() ? "Moonlight" : "moonlight").Any(c => c.Contains(" stream ", StringComparison.OrdinalIgnoreCase)),
        "parsec" => false, // parsecd stays running between sessions; no reliable signal
        "custom" => s.CustomProcess.Length > 0 && commandLines(s.CustomProcess).Count > 0,
        _ => false,
    };

    /// <summary>Hosts the client already knows, to choose from in Settings.</summary>
    public static List<string> KnownHosts(string client) => KnownHostEntries(client).Select(e => e.Name).Distinct().ToList();

    /// <summary>The address without a port, or empty.</summary>
    public static string AddressOnly(string? s)
    {
        s = s?.Trim() ?? "";
        var i = s.LastIndexOf(':');
        return i > 0 && s[(i + 1)..].All(char.IsAsciiDigit) ? s[..i] : s;
    }

    /// <summary>The client's known hosts with the address each one is reached at, when the client keeps one.</summary>
    public static List<HostEntry> KnownHostEntries(string client)
    {
        try
        {
            if (client == "punktfunk")
            {
                var file = OperatingSystem.IsWindows()
                    ? Path.Combine(AppData, "punktfunk", "client-known-hosts.json")
                    : Path.Combine(Home, ".config", "punktfunk", "client-known-hosts.json");
                if (!File.Exists(file)) return [];
                var hosts = JsonNode.Parse(File.ReadAllText(file))?["hosts"]?.AsArray();
                return hosts?.Select(h =>
                {
                    var name = h?["name"]?.GetValue<string>();
                    var addr = h?["addr"]?.GetValue<string>();
                    return name != null ? new HostEntry(name, AddressOnly(addr)) : addr != null ? new HostEntry(addr) : null;
                }).OfType<HostEntry>().DistinctBy(e => e.Name).ToList() ?? [];
            }
            if (client == "moonlight" && !OperatingSystem.IsWindows())
            {
                foreach (var f in new[] { Path.Combine(Home, ".config", "Moonlight Game Streaming Project", "Moonlight.conf"),
                                          Path.Combine(Home, ".var", "app", "com.moonlight_stream.Moonlight", "config", "Moonlight Game Streaming Project", "Moonlight.conf") })
                    if (File.Exists(f)) return ParseMoonlightHosts(File.ReadAllText(f)).Select(h => new HostEntry(h)).ToList();
            }
            if (client == "moonlight" && OperatingSystem.IsWindows()) return MoonlightRegistryHosts();
        }
        catch { }
        return [];
    }

    /// <summary>hosts\N\hostname=... lines from Moonlight's Qt settings file.</summary>
    internal static List<string> ParseMoonlightHosts(string conf) =>
        conf.Split('\n').Select(l => l.Trim())
            .Where(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^hosts\\\d+\\hostname=", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            .Select(l => l[(l.IndexOf('=') + 1)..].Trim()).Where(h => h.Length > 0).Distinct().ToList();

    static readonly HashSet<string> LoggedRecords = [];

    static List<HostEntry> MoonlightRegistryHosts()
    {
        var list = new List<HostEntry>();
        if (!OperatingSystem.IsWindows()) return list;
        using var root = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Moonlight Game Streaming Project\Moonlight\hosts");
        if (root == null) return list;
        foreach (var n in root.GetSubKeyNames())
        {
            using var k = root.OpenSubKey(n);
            if (k?.GetValue("hostname") is not string h || h.Length == 0) continue;
            // The address the person typed first, then the one Moonlight found on the LAN, then the remote one.
            var addr = "";
            foreach (var v in new[] { "manualaddress", "localaddress", "remoteaddress" })
            {
                addr = AddressOnly(k.GetValue(v) as string);
                if (addr.Length > 0) break;
            }
            lock (LoggedRecords)
                if (LoggedRecords.Add(h)) Log.Info("hosts", "moonlight record", ("host", h), ("address", addr), ("values", string.Join(",", k.GetValueNames())));
            list.Add(new HostEntry(h, addr));
        }
        return list.DistinctBy(e => e.Name).ToList();
    }

    const string MoonlightHostsKey = @"Software\Moonlight Game Streaming Project\Moonlight\hosts";
    static readonly string[] MoonlightHostValues = ["hostname", "manualaddress", "localaddress", "remoteaddress"];

    /// <summary>
    /// Deletes Moonlight's record of a host. Moonlight keeps its hosts as a numbered array under one key, so the records that
    /// stay are renumbered and the size is updated. Moonlight must not be running: it writes the list back when it exits.
    /// False when no record matched.
    /// </summary>
    public static bool RemoveMoonlightHost(HostEntry e)
    {
        if (!OperatingSystem.IsWindows()) return false;
        using var root = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(MoonlightHostsKey, writable: true);
        if (root == null) return false;
        var names = root.GetSubKeyNames().Where(n => n.Length > 0 && n.All(char.IsAsciiDigit)).OrderBy(n => int.Parse(n)).ToList();
        var keep = new List<Dictionary<string, (object Value, Microsoft.Win32.RegistryValueKind Kind)>>();
        var removed = false;
        foreach (var n in names)
        {
            using var k = root.OpenSubKey(n)!;
            var values = k.GetValueNames().ToDictionary(v => v,
                v => (Value: k.GetValue(v, null, Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames)!, Kind: k.GetValueKind(v)));
            if (MoonlightHostValues.Any(v => values.TryGetValue(v, out var x) && x.Value is string s && e.Is(s))) removed = true;
            else keep.Add(values);
        }
        if (!removed) return false;
        foreach (var n in names) root.DeleteSubKeyTree(n);
        for (int i = 0; i < keep.Count; i++)
        {
            using var k = root.CreateSubKey((i + 1).ToString());
            foreach (var (name, (value, kind)) in keep[i]) k.SetValue(name, value, kind);
        }
        root.SetValue("size", keep.Count, Microsoft.Win32.RegistryValueKind.DWord);
        Log.Info("hosts", "moonlight record removed", ("host", e.Name), ("left", keep.Count));
        return true;
    }

    /// <summary>Starts a command without a console window. Returns false if it couldn't be started.</summary>
    public static bool Start(Command? c, string what)
    {
        if (c == null) { Log.Warn("client", $"{what}: no command configured"); return false; }
        try
        {
            Process.Start(StartInfo(c, capture: false));
            Log.Info("client", what, ("command", c));
            return true;
        }
        catch (Exception ex) { Log.Error("client", what + " failed", ex, ("command", c)); return false; }
    }

    static ProcessStartInfo StartInfo(Command c, bool capture)
    {
        var psi = new ProcessStartInfo(c.Exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = capture, RedirectStandardError = capture };
        foreach (var a in c.Args) psi.ArgumentList.Add(a);
        if (Path.IsPathRooted(c.Exe) && Path.GetDirectoryName(c.Exe) is { } dir && Directory.Exists(dir)) psi.WorkingDirectory = dir;
        return psi;
    }

    /// <summary>
    /// Starts a command and passes each line it prints (stdout and stderr, on a background thread) to <paramref name="onLine"/>.
    /// The pipes are read until the process ends, so the client never blocks on a full pipe. Null when it could not be started.
    /// </summary>
    public static Process? StartCaptured(Command c, string what, Action<string> onLine)
    {
        try
        {
            var p = new Process { StartInfo = StartInfo(c, capture: true) };
            p.OutputDataReceived += (_, e) => { if (e.Data != null) onLine(e.Data); };
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) onLine(e.Data); };
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            Log.Info("client", what, ("command", c), ("captured", true));
            return p;
        }
        catch (Exception ex) { Log.Error("client", what + " failed", ex, ("command", c)); return null; }
    }

    /// <summary>Splits a command line on spaces, keeping "quoted parts" together.</summary>
    internal static Command? Split(string line)
    {
        var parts = new List<string>();
        var cur = new System.Text.StringBuilder();
        bool quoted = false;
        foreach (var ch in line.Trim())
        {
            if (ch == '"') { quoted = !quoted; continue; }
            if (ch == ' ' && !quoted) { if (cur.Length > 0) { parts.Add(cur.ToString()); cur.Clear(); } continue; }
            cur.Append(ch);
        }
        if (cur.Length > 0) parts.Add(cur.ToString());
        return parts.Count == 0 ? null : new Command(parts[0], parts.Skip(1).ToList());
    }

    static bool OnPath(string exe) => FindOnPath(exe, Environment.GetEnvironmentVariable("PATH") ?? "") != null;

    /// <summary>The first file named <paramref name="exe"/> in the directories of a PATH value, or null.</summary>
    public static string? FindOnPath(string exe, string path) =>
        path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Select(d => Path.Combine(d, exe)).FirstOrDefault(File.Exists);

    /// <summary>Command lines of running processes named <paramref name="name"/> on Linux (/proc).</summary>
    public static IReadOnlyList<string> LinuxCommandLines(string name)
    {
        var list = new List<string>();
        foreach (var p in Process.GetProcessesByName(name))
        {
            try { list.Add(File.ReadAllText($"/proc/{p.Id}/cmdline").Replace('\0', ' ')); } catch { list.Add(name); }
        }
        return list;
    }

    // ----------------------------------------------------------------- Punktfunk: who gets the Guide button

    static string PunktfunkSettingsFile => OperatingSystem.IsWindows()
        ? Path.Combine(AppData, "punktfunk", "client-windows-settings.json")
        : Path.Combine(Home, ".config", "punktfunk", "client-linux-settings.json");

    /// <summary>Punktfunk's "system_buttons": "forward" sends Guide to the host, "local" keeps it on this PC. Null if unknown.</summary>
    public static bool? GuideGoesToHost()
    {
        try
        {
            if (!File.Exists(PunktfunkSettingsFile)) return null;
            return JsonNode.Parse(File.ReadAllText(PunktfunkSettingsFile))?["system_buttons"]?.GetValue<string>() != "local";
        }
        catch { return null; }
    }

    /// <summary>Changes only "system_buttons" in Punktfunk's settings; it applies from the next stream.</summary>
    public static bool SetGuideGoesToHost(bool toHost)
    {
        try
        {
            if (!File.Exists(PunktfunkSettingsFile)) return false;
            var o = JsonNode.Parse(File.ReadAllText(PunktfunkSettingsFile)) as JsonObject;
            if (o == null) return false;
            o["system_buttons"] = toHost ? "forward" : "local";
            var tmp = PunktfunkSettingsFile + ".sd-tmp";
            File.WriteAllText(tmp, o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, PunktfunkSettingsFile, true);
            Log.Info("client", "Punktfunk Guide button", ("to", toHost ? "host" : "this PC"));
            return true;
        }
        catch (Exception ex) { Log.Error("client", "could not change Punktfunk's Guide setting", ex); return false; }
    }
}
