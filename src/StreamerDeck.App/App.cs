using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using StreamerDeck.App.Input;
using StreamerDeck.Core;

namespace StreamerDeck.App;

/// <summary>
/// StreamerDeck.exe                       the app
///   --test-input --dry-run --no-stream --no-watchdog --no-real-input   test switches
/// StreamerDeck.exe COMMAND               command line (prints to the console), see Usage
/// </summary>
public static class Program
{
    const string Usage = """
        StreamerDeck command line

          StreamerDeck.exe setup               pick the streaming client, host and what to stream (interactive)
          StreamerDeck.exe status              health checks
          StreamerDeck.exe client [NAME] [--host H] [--app bigpicture|desktop|NAME] [--launch CMD] [--process NAME]
                                 [--end CMD] [--exit-app on|off] [--sleep-host on|off] [--host-os windows|linux]
                                 [--host-sleep-command CMD] [--resolution WxH] [--fps N] [--bitrate KBPS] [--codec H.264|HEVC|AV1]
                                               show or set the streaming client (punktfunk, moonlight, parsec, custom)
                                               and what happens on the host when a stream ends
          StreamerDeck.exe stream              start the stream now
          StreamerDeck.exe first-run [undo]    run the one time setup now (installs Moonlight and the ViGEmBus driver when missing), or put back what it changed (Game Bar setting)
          StreamerDeck.exe pads [SECONDS]      read the controller for a few seconds
          StreamerDeck.exe audio-list | audio-default | audio-set-id ID [ROLES]
          StreamerDeck.exe render PNG          draw the home page to a PNG
          StreamerDeck.exe version
        """;

    [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);

    [STAThread]
    public static int Main(string[] args)
    {
        var logDir = Environment.GetEnvironmentVariable("STREAMERDECK_LOGDIR") is { Length: > 0 } d ? d : Path.Combine(AgentSettings.Dir, "logs");
        if (args.Length > 0 && !args[0].StartsWith("--")) return Cli(args, logDir);

        Log.Init(logDir, "streamerdeck");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("agent", "unhandled", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => e.SetObserved();

        var testInput = args.Contains("--test-input");
        if (testInput) { AgentSettings.FileName = "agent-test.json"; HostStore.FileName = "hosts-test.json"; }
        using var single = new Mutex(true, testInput ? @"Local\StreamerDeck.App.Test" : @"Local\StreamerDeck.App", out var first);
        if (!first) { Log.Info("agent", "already running; exiting"); return 0; }

        var opt = new AgentOptions(
            TestInput: testInput,
            DryRun: args.Contains("--dry-run"),
            NoStream: args.Contains("--no-stream"),
            NoWatchdog: args.Contains("--no-watchdog"),
            RealInput: !args.Contains("--no-real-input"));

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) => { Log.Error("agent", "ui exception", e.Exception); e.Handled = true; };
        AgentController? agent = null;
        TestServer? test = null;
        app.Startup += (_, _) =>
        {
            agent = new AgentController(opt);
            agent.Start();
            if (opt.TestInput) { test = new TestServer(agent); test.Start(); }
        };
        app.Exit += (_, _) => { test?.Dispose(); agent?.Dispose(); Log.Info("agent", "exit"); };
        return app.Run();
    }

    /// <summary>Sample data for screenshots: nothing from this PC.</summary>
    static Overlay.OverlayModel DemoModel()
    {
        var m = new Overlay.OverlayModel();
        m.HostChip.Label = "GamingPC"; m.HostChip.Text = "online"; m.HostChip.Level = Level.Ok;
        m.PadChip.Text = "Xbox controller"; m.PadChip.Level = Level.Ok;
        m.Subtitle = "LIVING-ROOM  ·  Moonlight";
        m.Clock = "8:30"; m.Date = "Friday, November 6";
        var st = m.Settings;
        st.Item("client").SetOptions([("Moonlight", "moonlight"), ("Punktfunk", "punktfunk"), ("Custom", "custom")], "moonlight");
        st.SetHosts([("GamingPC", "Upstairs gaming PC", "192.168.0.12"), ("OFFICE", "OFFICE", "192.168.0.31")]);
        var defaults = new AgentSettings();
        foreach (var item in st.Items.Where(i => i.Scope == Overlay.SettingScope.Agent && i.Key is not "client")) item.Show(defaults.Get(item.Key));
        st.ShowApplicable("moonlight", defaults.ConsoleMode, defaults.GuideOpensOverlay);
        st.Item("sleep-host").Show("on");
        return m;
    }

    static int Cli(string[] args, string logDir)
    {
        // A WinExe has no console; write to the caller's (cmd, PowerShell, SSH) when there is one.
        if (!Console.IsOutputRedirected) AttachConsole(-1);
        var output = Console.Out;
        Log.Init(logDir, "cli");
        try
        {
            switch (args[0].ToLowerInvariant())
            {
                case "status":
                {
                    var r = Health.CollectAsync().GetAwaiter().GetResult();
                    output.WriteLine();
                    output.Write(r.ToText());
                    return r.AllGreen ? 0 : 1;
                }
                case "audio-default":
                {
                    var s = AgentSettings.Load();
                    var before = Audio.IsDefault(s.AudioDeviceMatch);
                    output.WriteLine(before ? "already the default: " + Audio.Find(s.AudioDeviceMatch)?.Name : Audio.SetDefault(s.AudioDeviceMatch));
                    return Audio.IsDefault(s.AudioDeviceMatch) ? 0 : 1;
                }
                case "audio-set-id" when args.Length > 1:
                {
                    // For uninstall: put back a previous default device by its endpoint id.
                    var ep = Audio.RenderEndpoints().FirstOrDefault(e => string.Equals(e.Id, args[1], StringComparison.OrdinalIgnoreCase));
                    if (ep == null) { output.WriteLine("no such playback device: " + args[1]); return 1; }
                    var roles = args.Length > 2 ? args[2].Split(',').Select(int.Parse).Where(r => r is >= 0 and <= 2).ToArray() : null;
                    output.WriteLine(Audio.SetDefault(ep.Name, roles));
                    return 0;
                }
                case "pads":
                {
                    // XInput read test: what each source sees over a few seconds (press buttons meanwhile).
                    var seconds = args.Length > 1 && int.TryParse(args[1], out var s) ? s : 5;
                    var x = new Input.XInputSource();
                    var w = new Input.WgiSource();
                    output.WriteLine($"reading controllers for {seconds} s (XInput {x.Name})…");
                    Input.Pad seen = Input.Pad.None;
                    string? src = null;
                    var end = DateTime.Now.AddSeconds(seconds);
                    while (DateTime.Now < end)
                    {
                        var r = x.Poll() ?? w.Poll();
                        if (r is { } st) { src ??= st.Source; seen |= st.Buttons; }
                        Thread.Sleep(16);
                    }
                    output.WriteLine(src == null ? "no XInput/WGI controller connected" : $"controller on {src}; buttons seen: {seen}");
                    return src == null ? 1 : 0;
                }
                case "audio-list":
                    foreach (var e in Audio.RenderEndpoints())
                        output.WriteLine($"{(e.Active ? "active " : "       ")}{e.Name}  {e.Id}  default:{string.Join(",", Enumerable.Range(0, 3).Where(r => string.Equals(Audio.DefaultId(r), e.Id, StringComparison.OrdinalIgnoreCase)))}");
                    return 0;
                case "demo-screens" when args.Length > 1:
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    Directory.CreateDirectory(args[1]);
                    var m = DemoModel();
                    var w = new Overlay.OverlayWindow(m);
                    void Shot(string name) { w.SaveRender(Path.Combine(args[1], name)); output.WriteLine("rendered " + name); }
                    m.Page = "settings";
                    Shot("settings.png");
                    w.SetBackdrop("silk");
                    Shot("settings-silk.png");
                    w.SetBackdrop("aurora");
                    Shot("settings-aurora.png");
                    w.SetBackdrop("facets");
                    Shot("settings-facets.png");
                    w.SetBackdrop("static");
                    Shot("settings-static.png");
                    w.SetBackdrop("drift");
                    foreach (var sc in Overlay.Scheme.All.Skip(1))
                    {
                        Overlay.Scheme.Current = sc;
                        w.ApplyScheme();
                        Shot("settings-" + sc.Id + ".png");
                    }
                    Overlay.Scheme.Current = Overlay.Scheme.Winter;
                    w.ApplyScheme();
                    m.Settings.Show("appearance");
                    m.Push("area", "Appearance");
                    m.Picker.Open("Accent", System.Windows.Media.Color.FromRgb(0xFF, 0x8A, 0x3D));
                    Shot("picker.png");
                    m.Picker.Close();
                    m.Pop();
                    m.Settings.Show("streaming");
                    m.Push("area", "Streaming");
                    m.Settings.Index = m.Settings.Items.IndexOf(m.Settings.Item("sleep-host"));
                    Shot("settings-stream-end.png");
                    m.FocusCrumbs();
                    Shot("settings-area-crumbs.png");
                    m.FocusContent();
                    m.Settings.ShowApplicable("custom", true, true);
                    m.Settings.Item("custom-launch").SetText(@"C:\Tools\stream-client.exe --fullscreen --host GamingPC");
                    m.Settings.Index = m.Settings.Items.IndexOf(m.Settings.Item("custom-launch"));
                    Shot("settings-text.png");
                    m.Page = "settings";
                    m.Settings.Show("app");
                    m.Push("area", "App");
                    m.Settings.Index = m.Settings.Items.IndexOf(m.Settings.Item("console-mode"));
                    Shot("settings-app.png");
                    m.Page = "settings";
                    m.Settings.Show("hosts", Overlay.SettingsModel.HostRowPrefix + "GamingPC");
                    m.Push("area", "Host management");
                    Shot("settings-hosts.png");
                    m.Page = "settings";
                    m.Push("about", "About");
                    Shot("about.png");
                    m.Page = "settings";
                    m.Settings.Show("");
                    m.Push("health", "Health");
                    m.HealthSummary = "all green";
                    foreach (var (n, d) in new[] { ("Streaming client", "Moonlight · Steam Big Picture"), ("GamingPC reachable", "yes"), ("Streaming now", "no"),
                        ("Guide opens Game Bar", "no (Guide goes to the stream)"), ("Audio device", "system default"), ("SSH client", "installed (key login to the host is not checked)") })
                        m.HealthRows.Add(new HealthRow(n, Level.Ok, d));
                    Shot("health.png");
                    m.FocusCrumbs();
                    Shot("health-crumbs.png");
                    m.Page = "settings";
                    m.Osk.Open("Host address", "192.168.0.20");
                    m.Push("keyboard");
                    Shot("keyboard.png");
                    string[] apps = ["Desktop", "Steam Big Picture", "Baldur's Gate 3", "Cyberpunk 2077", "Elden Ring", "Forza Horizon 5", "Hades II", "Hollow Knight",
                        "Red Dead Redemption 2", "The Witcher 3: Wild Hunt", "Doom Eternal", "Disco Elysium"];
                    m.Home.Show([new("Upstairs gaming PC", "192.168.0.12"), new("Office PC", "192.168.0.31"), new("Basement")], "Upstairs gaming PC");
                    m.Page = "home";
                    Shot("home-hosts.png");
                    m.Home.Show([], "");
                    Shot("home-no-hosts.png");
                    m.Home.Show([new("Upstairs gaming PC", "192.168.0.12"), new("Office PC", "192.168.0.31"), new("Basement")], "Upstairs gaming PC");
                    m.HostMenu.ShowAddChoice();
                    m.Push("hostmenu", "Add host");
                    Shot("add-host.png");
                    m.HostMenu.ShowFind([new FoundHost("GAMINGPC", "192.168.0.12", 47989), new FoundHost("OFFICE", "192.168.0.31", 47989)]);
                    m.Push("hostmenu", "Auto find");
                    Shot("add-host-find.png");
                    m.Pair.Start("192.168.0.12", "4821");
                    m.Push("pair", "Pair host");
                    Shot("add-host-pair.png");
                    m.Osk.Open("Name this host", "GAMINGPC");
                    m.Push("keyboard");
                    Shot("add-host-name.png");
                    m.Pop();
                    m.Added.Show("Upstairs gaming PC");
                    m.Push("added");
                    Shot("add-host-done.png");
                    m.Page = "home";
                    m.Games.Start("Upstairs gaming PC");
                    m.Games.Show(apps, "Steam Big Picture");
                    m.Push("apps", "Upstairs gaming PC");
                    Shot("home-apps.png");
                    m.FocusCrumbs();
                    Shot("home-apps-crumbs.png");
                    m.Page = "home";
                    m.HostMenu.Open(new HostEntry("DESKTOP-47RPC2S", "192.168.0.12", "Upstairs gaming PC"), canPair: true);
                    m.Push("hostmenu");
                    Shot("host-menu.png");
                    m.HostMenu.ShowEdit(false);
                    Shot("host-edit.png");
                    m.HostMenu.ShowDelete();
                    Shot("host-delete.png");
                    m.Page = "home";
                    m.FocusTabs();
                    Shot("home-tabs.png");
                    m.FocusTabs(Overlay.OverlayModel.PowerTab);
                    Shot("home-power-focus.png");
                    m.Page = "power";
                    Shot("power.png");
                    m.Page = "home";
                    foreach (var (name, t) in new[] { ("intro-wipe.png", 0.6), ("intro-logo.png", 2.0), ("intro-collapse.png", 2.85), ("intro-fly.png", 4.2), ("intro-fade.png", 6.0), ("intro-reveal.png", 8.2) })
                    {
                        w.PoseIntro(t);
                        Shot(name);
                    }
                    w.ClearIntro();
                    var bar = new Overlay.BarModel();
                    var barWindow = new Overlay.StreamBarWindow(bar);
                    bar.Items[0].IsOn = true;
                    bar.Index = 2;
                    barWindow.SaveRender(Path.Combine(args[1], "bar.png"));
                    bar.Index = 4;
                    bar.PowerOpen = true;
                    barWindow.SaveRender(Path.Combine(args[1], "bar-power.png"));
                    bar.PowerOpen = false;
                    bar.Index = 1;
                    bar.KeyboardOpen = true;
                    barWindow.SaveRender(Path.Combine(args[1], "bar-keyboard.png"));
                    bar.Keys.CloseOnEnter = true;
                    foreach (var c in new[] { Cmd.Down, Cmd.Down, Cmd.Down, Cmd.Left, Cmd.Select, Cmd.Right, Cmd.Right, Cmd.Select })
                        bar.Keys.Handle(c); // Ctrl and Caps on, focus on Caps
                    barWindow.SaveRender(Path.Combine(args[1], "bar-keyboard-latched.png"));
                    bar.Keys.CloseOnEnter = false;
                    bar.KeyboardOpen = false;
                    bar.MenuOpen = true;
                    barWindow.SaveRender(Path.Combine(args[1], "bar-menu.png"));
                    bar.MenuOpen = false;
                    bar.Index = 2;
                    bar.MenuOpen = true;
                    barWindow.SaveRender(Path.Combine(args[1], "bar-guide-menu.png"));
                    bar.MenuOpen = false;
                    bar.Index = 1;
                    var defaults = new AgentSettings();
                    bar.OpenOptions();
                    foreach (var row in bar.OptionRows) row.Show(defaults.Get(row.Key));
                    barWindow.SaveRender(Path.Combine(args[1], "bar-keyboard-options.png"));
                    bar.OptionsOpen = false;
                    output.WriteLine("rendered bar.png, bar-power.png, bar-keyboard.png, bar-keyboard-latched.png, bar-menu.png, bar-guide-menu.png, bar-keyboard-options.png");
                    var splash = new Overlay.SplashWindow();
                    splash.Prepare("Steam Big Picture", "on Upstairs gaming PC", "Starting RTSP handshake...");
                    splash.SaveRender(Path.Combine(args[1], "splash.png"));
                    output.WriteLine("rendered splash.png");
                    return 0;
                }
                case "render" when args.Length > 1:
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    var model = new Overlay.OverlayModel();
                    model.HostChip.Text = "online"; model.HostChip.Level = Level.Ok;
                    model.PadChip.Text = "xinput0"; model.PadChip.Level = Level.Ok;
                    model.Clock = DateTime.Now.ToString("h:mm"); model.Date = DateTime.Now.ToString("dddd, MMMM d");
                    var w = new Overlay.OverlayWindow(model);
                    w.SaveRender(args[1]);
                    output.WriteLine("rendered " + args[1]);
                    return 0;
                }
                case "version":
                    output.WriteLine(typeof(Program).Assembly.GetName().Version);
                    return 0;
                case "client": return ClientCmd(args[1..]);
                case "stream": return StreamClients.Start(StreamClients.Launch(AgentSettings.Load().ToClient()), "launch the stream") ? 0 : 1;
                case "setup": return SetupCmd();
                case "first-run":
                    if (args.Length > 1 && args[1] == "undo")
                    {
                        FirstRun.Undo();
                        output.WriteLine("first run changes undone (the ViGEmBus driver stays; remove it in Windows Settings, Apps)");
                        return 0;
                    }
                    output.WriteLine(FirstRun.Apply() ? "first run setup done" : "first run setup was already done");
                    var ok = true;
                    if (FirstRun.MoonlightInstalledAsync().GetAwaiter().GetResult()) output.WriteLine("Moonlight: installed");
                    else
                    {
                        output.WriteLine("Moonlight: not found, installing (accept the Windows prompt)");
                        var installed = FirstRun.InstallMoonlightAsync().GetAwaiter().GetResult();
                        output.WriteLine(installed ? "Moonlight: installed" : "Moonlight: install failed");
                        ok &= installed;
                    }
                    if (FirstRun.ViGemInstalled) output.WriteLine("ViGEmBus: installed");
                    else if (FirstRun.FindViGemInstaller() == null)
                    {
                        output.WriteLine("ViGEmBus: " + FirstRun.ViGemMissingText);
                        ok = false;
                    }
                    else
                    {
                        output.WriteLine("ViGEmBus: not found, installing (accept the Windows prompt)");
                        var installed = FirstRun.InstallViGemAsync().GetAwaiter().GetResult();
                        output.WriteLine(installed ? "ViGEmBus: installed" : "ViGEmBus: install failed");
                        ok &= installed;
                    }
                    return ok ? 0 : 1;
                case "help" or "-h":
                    output.WriteLine(Usage);
                    return 0;
                default:
                    output.WriteLine(Usage);
                    return 2;
            }
        }
        catch (Exception ex)
        {
            output.WriteLine("error: " + ex.Message);
            return 1;
        }
        finally { output.Flush(); }
    }

    static int ClientCmd(string[] a)
    {
        var o = UserSettingsFile.Read();
        if (a.Length > 0 && !a[0].StartsWith("--"))
        {
            if (!StreamClients.Ids.Contains(a[0])) { Console.WriteLine("client must be one of: " + string.Join(", ", StreamClients.Ids)); return 2; }
            o["Client"] = a[0];
        }
        for (int i = 0; i < a.Length - 1; i++)
        {
            var v = a[i + 1];
            switch (a[i])
            {
                case "--host": o["Host"] = v; break;
                case "--app": o["App"] = v.Trim().Length > 0 ? v.Trim() : "bigpicture"; break;
                case "--launch": o["CustomLaunch"] = v; break;
                case "--process": o["CustomProcess"] = v; break;
                case "--end": o["CustomEnd"] = v; break;
                case "--exit-app": o["ExitAppOnDisconnect"] = v != "off"; break;
                case "--sleep-host": o["SleepHostOnDisconnect"] = v == "on"; break;
                case "--host-os": o["HostOs"] = v == "linux" ? "linux" : "windows"; break;
                case "--host-sleep-command": o["HostSleepCommand"] = v; break;
                case "--resolution": o["Resolution"] = v; break;
                case "--fps": o["Fps"] = int.TryParse(v, out var fps) ? fps : 0; break;
                case "--bitrate": o["Bitrate"] = int.TryParse(v, out var kbps) ? kbps : 0; break;
                case "--codec": o["Codec"] = v; break;
            }
        }
        if (a.Length > 0) UserSettingsFile.Write(o);
        var c = AgentSettings.Load().ToClient();
        Console.WriteLine($"Client: {StreamClients.DisplayName(c.Client)}");
        Console.WriteLine($"Host:   {(c.Host.Length > 0 ? c.Host : "(client default)")}");
        Console.WriteLine($"App:    {StreamClients.AppName(c.App)}");
        Console.WriteLine($"Start:  {StreamClients.Launch(c)?.ToString() ?? "(not configured)"}");
        Console.WriteLine($"When the stream ends: {(c.ExitAppOnDisconnect ? $"close it on the host ({StreamClients.EndCommand(c)?.ToString() ?? "nothing to run"})" : "leave the host as is")}");
        Console.WriteLine($"                      {(c.SleepHostOnDisconnect ? $"put the host to sleep ({StreamClients.HostSleep(c)?.ToString() ?? "no host set"})" : "host stays awake")}");
        var known = StreamClients.KnownHosts(c.Client);
        if (known.Count > 0) Console.WriteLine($"Hosts this client knows: {string.Join(", ", known)}");
        Console.WriteLine($"(saved in {UserSettingsFile.PathFor()})");
        return 0;
    }

    static int SetupCmd()
    {
        Console.WriteLine("StreamerDeck setup\n");
        var installed = StreamClients.Ids.Where(StreamClients.IsInstalled).ToList();
        for (int n = 0; n < installed.Count; n++) Console.WriteLine($"  {n + 1}. {StreamClients.DisplayName(installed[n])}");
        Console.Write($"Streaming client? [1-{installed.Count}, Enter = 1] ");
        var pick = int.TryParse(Console.ReadLine(), out var k) && k >= 1 && k <= installed.Count ? installed[k - 1] : installed[0];
        var args = new List<string> { pick };
        var hosts = StreamClients.KnownHosts(pick);
        if (hosts.Count > 0)
        {
            for (int n = 0; n < hosts.Count; n++) Console.WriteLine($"  {n + 1}. {hosts[n]}");
            Console.Write($"Host to stream from? [1-{hosts.Count}, Enter = 1] ");
            var h = int.TryParse(Console.ReadLine(), out var hk) && hk >= 1 && hk <= hosts.Count ? hosts[hk - 1] : hosts[0];
            args.AddRange(["--host", h]);
        }
        else if (pick != "custom")
        {
            Console.Write(pick == "parsec" ? "Parsec peer id of the host: " : "Host name or address to stream from (Enter = the client's default): ");
            var h = Console.ReadLine()?.Trim();
            if (!string.IsNullOrEmpty(h)) args.AddRange(["--host", h]);
        }
        else
        {
            Console.Write("Command that starts a stream: ");
            args.AddRange(["--launch", Console.ReadLine() ?? ""]);
            Console.Write("Process name that means a stream is running (optional): ");
            args.AddRange(["--process", Console.ReadLine() ?? ""]);
        }
        args.AddRange(["--app", Ask("Stream Steam Big Picture (instead of the desktop)? [Y/n] ", true) ? "bigpicture" : "desktop"]);
        ClientCmd([.. args]);
        Console.WriteLine("\nDone. Check with: StreamerDeck.exe status");
        return 0;
    }

    static bool Ask(string q, bool def)
    {
        Console.Write(q);
        var a = Console.ReadLine()?.Trim().ToLowerInvariant();
        return string.IsNullOrEmpty(a) ? def : a.StartsWith('y');
    }
}
