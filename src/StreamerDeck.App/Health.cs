using System.Diagnostics;
using System.Text;
using Microsoft.Win32;
using StreamerDeck.Core;

namespace StreamerDeck.App;

public enum Level { Ok, Warn, Bad, Info }

public sealed record HealthRow(string Name, Level Level, string Detail);

public sealed record HealthReport(List<HealthRow> Rows, List<string> Log)
{
    public bool AllGreen => Rows.All(r => r.Level is Level.Ok or Level.Info);

    public string ToText()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"StreamerDeck status  {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        foreach (var r in Rows)
            sb.AppendLine($"{r.Name,-30} {(r.Level switch { Level.Ok => "OK", Level.Warn => "CHECK", Level.Bad => "FAIL", _ => "" }),-6}{r.Detail.Replace(" · ", " - ")}");
        sb.AppendLine().AppendLine("Log:");
        foreach (var l in Log) sb.AppendLine("  " + l);
        sb.AppendLine().AppendLine(AllGreen ? "All green." : "Some checks need attention.");
        return sb.ToString();
    }
}

/// <summary>Client, host, stream and Windows setting checks shown on the Health page and by `StreamerDeck.exe status`.</summary>
public static class Health
{
    /// <summary>The Guide driver row: installed, missing with an installer to run, or missing with nothing to install from.</summary>
    public static HealthRow ViGemRow(bool installed, bool installerBundled) =>
        installed ? new("Guide driver", Level.Ok, "ViGEmBus installed")
        : installerBundled ? new("Guide driver", Level.Warn, "ViGEmBus missing (first run installs it)")
        : new("Guide driver", Level.Warn, "ViGEmBus missing and no installer in redist. Get version 1.22.0 from github.com/nefarius/ViGEmBus/releases");

    /// <summary>Set by the running app. From the command line it stays false and the client settings come from the file.</summary>
    public static bool AppRunning { get; set; }

    public static async Task<HealthReport> CollectAsync(bool includeHost = true)
    {
        var rows = new List<HealthRow>();
        if (!AppRunning) Client.Settings = AgentSettings.Load().ToClient();

        var launch = StreamClients.Launch(Client.Settings);
        rows.Add(new("Streaming client", launch == null ? Level.Warn : Level.Ok,
            launch == null ? $"{Client.Name}: no host set (Settings > Host management)" : $"{Client.Name} · {StreamClients.AppName(Client.Settings.App)}"));
        if (includeHost)
        {
            var code = await Client.ReachableAsync(TimeSpan.FromSeconds(8));
            if (code != -2)
                rows.Add(new($"{Client.HostLabel} reachable", code == 0 ? Level.Ok : Level.Warn, code == 0 ? "yes" : $"no (exit {code})"));
        }
        rows.Add(new("Streaming now", Level.Info, Client.Streaming() ? "yes" : "no"));

        var gamebar = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", null);
        var gamebarOff = gamebar is int g && g == 0;
        rows.Add(new("Guide opens Game Bar", gamebarOff ? Level.Ok : Level.Warn, gamebarOff ? "no (Guide goes to the stream)" : "yes (first run setup turns it off)"));
        rows.Add(ViGemRow(FirstRun.ViGemInstalled, FirstRun.FindViGemInstaller() != null));
        var settings = AgentSettings.Load();
        if (settings.AudioDeviceMatch.Length == 0) rows.Add(new("Audio device", Level.Info, "system default"));
        else
        {
            var audioOk = Audio.IsDefault(settings.AudioDeviceMatch);
            rows.Add(new("Audio device", audioOk ? Level.Ok : Level.Warn, audioOk ? Audio.Find(settings.AudioDeviceMatch)?.Name ?? "" : $"not the {settings.AudioDeviceMatch}"));
        }
        if (StreamClients.NeedsSsh(Client.Settings, settings.SshUsed))
        {
            var ssh = StreamClients.FindOnPath("ssh.exe", Environment.GetEnvironmentVariable("PATH") ?? "");
            rows.Add(new("SSH client", ssh != null ? Level.Ok : Level.Bad,
                ssh != null ? "installed (key login to the host is not checked)" : "ssh.exe not found (add OpenSSH Client in Windows optional features)"));
        }

        return new HealthReport(rows, Log.Tail(6).ToList());
    }
}
