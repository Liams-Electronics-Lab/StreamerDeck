using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using StreamerDeck.Core;

namespace StreamerDeck.App;

/// <summary>What first run setup changed, so it can be put back.</summary>
public sealed class FirstRunState
{
    public bool Done { get; set; }
    /// <summary>True when setup wrote the Game Bar value (it was not already off).</summary>
    public bool GameBarChanged { get; set; }
    /// <summary>The Game Bar value before the change, or -1 when the value did not exist.</summary>
    public int GameBarBefore { get; set; } = -1;
    /// <summary>The Moonlight install was started once; later starts only report it missing.</summary>
    public bool MoonlightInstallTried { get; set; }
    /// <summary>The ViGEmBus install was started once; a declined or failed install is not retried on every start.</summary>
    public bool ViGemInstallTried { get; set; }
    /// <summary>The toast about a missing ViGEmBus installer was shown once.</summary>
    public bool ViGemMissingNoted { get; set; }
}

/// <summary>
/// First run setup, no admin: turns off "controller opens Game Bar" for this user so the Guide button reaches the stream,
/// and finds Moonlight. The change is recorded in data\firstrun.json and undone with `StreamerDeck.exe first-run undo`.
/// </summary>
public static class FirstRun
{
    const string GameBarKey = @"Software\Microsoft\GameBar";
    const string GameBarValue = "UseNexusForGameBarEnabled";

    static string FilePath => Path.Combine(AgentSettings.Dir, "firstrun.json");

    public static FirstRunState Load()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<FirstRunState>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception ex) { Log.Warn("firstrun", "state unreadable", ("error", ex.Message)); }
        return new();
    }

    static void Save(FirstRunState st)
    {
        Directory.CreateDirectory(AgentSettings.Dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(st, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Runs the setup once. Returns true when it did something.</summary>
    public static bool Apply()
    {
        var st = Load();
        if (st.Done) return false;
        using (var key = Registry.CurrentUser.CreateSubKey(GameBarKey))
        {
            var before = key.GetValue(GameBarValue) is int v ? v : -1;
            if (before != 0)
            {
                st.GameBarBefore = before;
                st.GameBarChanged = true;
                key.SetValue(GameBarValue, 0, RegistryValueKind.DWord);
            }
        }
        st.Done = true;
        Save(st);
        Log.Info("firstrun", "applied", ("game_bar_changed", st.GameBarChanged), ("game_bar_before", st.GameBarBefore));
        return true;
    }

    /// <summary>Puts the Game Bar value back and forgets that setup ran.</summary>
    public static void Undo()
    {
        var st = Load();
        if (st.GameBarChanged)
        {
            using var key = Registry.CurrentUser.CreateSubKey(GameBarKey);
            if (st.GameBarBefore < 0) key.DeleteValue(GameBarValue, false);
            else key.SetValue(GameBarValue, st.GameBarBefore, RegistryValueKind.DWord);
        }
        if (File.Exists(FilePath)) File.Delete(FilePath);
        Log.Info("firstrun", "undone", ("game_bar_restored", st.GameBarChanged));
    }

    /// <summary>True the first time it is called, so a declined or failed install is not retried on every start.</summary>
    public static bool TakeInstallAttempt()
    {
        var st = Load();
        if (st.MoonlightInstallTried) return false;
        st.MoonlightInstallTried = true;
        Save(st);
        return true;
    }

    /// <summary>Installs the bundled Moonlight, or uses winget without one (one Windows UAC prompt). True when the program is there afterwards.</summary>
    public static async Task<bool> InstallMoonlightAsync(CancellationToken ct = default)
    {
        var exe = Path.Combine(RedistDir, "MoonlightSetup-6.2.0.exe");
        if (File.Exists(exe))
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo(exe, "/quiet /norestart") { UseShellExecute = true, Verb = "runas" });
                if (p == null) return false;
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromMinutes(10));
                await p.WaitForExitAsync(limit.Token);
                Log.Info("firstrun", "Moonlight install", ("code", p.ExitCode));
                return File.Exists(StreamClients.MoonlightPath);
            }
            catch (Win32Exception ex) { Log.Warn("firstrun", "Moonlight install not started", ("error", ex.Message)); return false; }
            catch (OperationCanceledException) { Log.Warn("firstrun", "Moonlight install timed out"); return false; }
        }
        if (!File.Exists(StreamClients.WingetPath)) { Log.Warn("firstrun", "winget not found"); return false; }
        var (code, _) = await Client.RunOutputAsync(new(StreamClients.WingetPath, StreamClients.WingetInstallArgs(StreamClients.MoonlightWingetId)), TimeSpan.FromMinutes(10), ct);
        var ok = code == 0 && File.Exists(StreamClients.MoonlightPath);
        Log.Info("firstrun", "winget install", ("code", code), ("installed", ok));
        return ok;
    }

    public const string ViGemReleaseUrl = "https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0";

    /// <summary>What to do when ViGEmBus is missing and redist holds no installer.</summary>
    public const string ViGemMissingText = "ViGEmBus is missing and its installer is not in the redist folder. Download version 1.22.0 from " + ViGemReleaseUrl + " and run it, or put it in the redist folder and run StreamerDeck.exe first-run";

    /// <summary>Quiet switches for the ViGEmBus installer (a WiX bundle).</summary>
    public const string ViGemInstallArgs = "/quiet /norestart";

    /// <summary>The ViGEmBus driver service exists. Readable without admin.</summary>
    public static bool ViGemInstalled
    {
        get
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\ViGEmBus");
            return key != null;
        }
    }

    /// <summary>Installers shipped with the app.</summary>
    static string RedistDir => Path.Combine(AppContext.BaseDirectory, "redist");

    /// <summary>The bundled ViGEmBus installer in <paramref name="dir"/> (the newest by file name), or null.</summary>
    public static string? FindViGemInstaller(string? dir = null)
    {
        dir ??= RedistDir;
        if (!Directory.Exists(dir)) return null;
        return Directory.GetFiles(dir, "ViGEmBus*.exe").OrderByDescending(Path.GetFileName, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
    }

    /// <summary>True the first time it is called, so a declined or failed install is not retried on every start.</summary>
    public static bool TakeViGemAttempt()
    {
        var st = Load();
        if (st.ViGemInstallTried) return false;
        st.ViGemInstallTried = true;
        Save(st);
        return true;
    }

    /// <summary>True the first time it is called, so the missing installer is reported once and not on every start.</summary>
    public static bool TakeViGemMissingNote()
    {
        var st = Load();
        if (st.ViGemMissingNoted) return false;
        st.ViGemMissingNoted = true;
        Save(st);
        return true;
    }

    /// <summary>Installs the bundled ViGEmBus driver (one UAC prompt, machine wide). True when the driver is there afterwards.</summary>
    public static async Task<bool> InstallViGemAsync(CancellationToken ct = default)
    {
        if (ViGemInstalled) return true;
        var exe = FindViGemInstaller();
        if (exe == null) { Log.Warn("firstrun", "ViGEmBus installer not found"); return false; }
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, ViGemInstallArgs) { UseShellExecute = true, Verb = "runas" });
            if (p == null) return false;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromMinutes(5));
            await p.WaitForExitAsync(limit.Token);
            var ok = ViGemInstalled;
            Log.Info("firstrun", "ViGEmBus install", ("code", p.ExitCode), ("installed", ok));
            return ok;
        }
        catch (Win32Exception ex) { Log.Warn("firstrun", "ViGEmBus install not started", ("error", ex.Message)); return false; }
        catch (OperationCanceledException) { Log.Warn("firstrun", "ViGEmBus install timed out"); return false; }
    }

    /// <summary>Moonlight is installed: its program is at the default path, or winget lists the package.</summary>
    public static async Task<bool> MoonlightInstalledAsync(CancellationToken ct = default)
    {
        if (File.Exists(StreamClients.MoonlightPath)) return true;
        if (!File.Exists(StreamClients.WingetPath)) return false;
        var (code, output) = await Client.RunOutputAsync(new(StreamClients.WingetPath, StreamClients.WingetListArgs(StreamClients.MoonlightWingetId)), TimeSpan.FromSeconds(30), ct);
        Log.Info("firstrun", "winget list", ("code", code));
        return code == 0 && StreamClients.WingetListHas(output, StreamClients.MoonlightWingetId);
    }
}
