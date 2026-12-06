using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace StreamerDeck.Core;

/// <summary>
/// A host as the home screen shows it. <see cref="Name"/> is the machine's own name (what the client is given), the address
/// is the one it is reached at when one is known, and <see cref="Alias"/> is the friendly name set in StreamerDeck.
/// </summary>
public sealed record HostEntry(string Name, string Address = "", string Alias = "")
{
    /// <summary>What the tile and the breadcrumb call the host.</summary>
    public string Title => Alias.Length > 0 ? Alias : Name;

    /// <summary>The second line of the tile: the address, or the machine name when a friendly name hides it.</summary>
    public string Detail => Address.Length > 0 ? Address : Alias.Length > 0 ? Name : "";

    /// <summary>True when <paramref name="s"/> is this host's name or its address (a port is ignored).</summary>
    public bool Is(string? s)
    {
        var a = StreamClients.AddressOnly(s);
        return a.Length > 0 && (string.Equals(Name, a, StringComparison.OrdinalIgnoreCase) ||
            Address.Length > 0 && string.Equals(Address, a, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// Hosts added in StreamerDeck and the friendly names given to any host, kept in data\hosts.json. Hosts the client already
/// knows (paired in Moonlight) are merged in by <see cref="Entries"/> and never stored as hosts here; only their names are.
/// </summary>
public sealed class HostStore
{
    // A host name or IPv4 address with an optional port. IPv6 literals are not accepted.
    static readonly Regex Valid = new(@"^[A-Za-z0-9]([A-Za-z0-9.\-]{0,251}[A-Za-z0-9])?(:\d{1,5})?$");

    readonly string _path;
    readonly List<string> _hosts = [];
    // Friendly names, keyed by the machine name of the host they belong to.
    readonly Dictionary<string, string> _aliases = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Test instances use their own file so a test can never change the real list.</summary>
    public static string FileName { get; set; } = "hosts.json";
    public static string DefaultPath => Path.Combine(UserSettingsFile.Dir, FileName);

    public IReadOnlyList<string> Hosts => _hosts;

    public HostStore(string path)
    {
        _path = path;
        try
        {
            if (!File.Exists(path)) return;
            // The first versions kept a bare array of hosts.
            var node = JsonNode.Parse(File.ReadAllText(path));
            var list = node as JsonArray ?? (node as JsonObject)?["hosts"] as JsonArray;
            if (list != null)
                _hosts.AddRange(list.Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? Clean(s) : null)
                    .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase));
            if ((node as JsonObject)?["aliases"] is JsonObject names)
                foreach (var (key, value) in names)
                    // The key is a machine name as the client reports it, so it is not held to the rules of an address.
                    if (key.Length > 0 && value is JsonValue v && v.TryGetValue<string>(out var a) && CleanAlias(a) is { Length: > 0 } alias)
                        _aliases[key] = alias;
        }
        catch (Exception ex) { Log.Warn("hosts", "unreadable; starting empty", ("error", ex.Message)); }
    }

    /// <summary>The trimmed address, or null when it is not a valid host name or address.</summary>
    public static string? Clean(string? s)
    {
        s = s?.Trim();
        if (s == null || !Valid.IsMatch(s)) return null;
        var i = s.LastIndexOf(':');
        return i < 0 || int.Parse(s[(i + 1)..]) is >= 1 and <= 65535 ? s : null;
    }

    /// <summary>A friendly name without control characters, at most 40 long. Empty clears the name.</summary>
    public static string CleanAlias(string? s)
    {
        var t = new string((s ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        return t.Length > 40 ? t[..40].TrimEnd() : t;
    }

    /// <summary>The friendly name of a host, or empty.</summary>
    public string AliasOf(HostEntry e) => _aliases.FirstOrDefault(a => e.Is(a.Key)).Value ?? "";

    /// <summary>Gives a host a friendly name, or takes it away when <paramref name="alias"/> is empty.</summary>
    public void SetAlias(HostEntry e, string alias)
    {
        foreach (var k in _aliases.Keys.Where(e.Is).ToList()) _aliases.Remove(k);
        alias = CleanAlias(alias);
        if (alias.Length > 0) _aliases[e.Name] = alias;
        Save();
    }

    /// <summary>
    /// Changes the address of a host stored here and returns it. Null when the input is not valid, the host is not stored here
    /// (the client keeps its own hosts' addresses) or another stored host already has that address.
    /// </summary>
    public string? SetAddress(HostEntry e, string input)
    {
        if (Clean(input) is not { } h) return null;
        var i = _hosts.FindIndex(x => e.Is(x));
        if (i < 0) return null;
        if (_hosts.Where((_, j) => j != i).Any(x => x.Equals(h, StringComparison.OrdinalIgnoreCase))) return null;
        var old = _hosts[i];
        _hosts[i] = h;
        if (_aliases.Remove(old, out var alias)) _aliases[h] = alias;
        Save();
        return h;
    }

    /// <summary>Stores a host and returns its address, or null when the input is not valid. Adding a host again changes nothing.</summary>
    public string? Add(string input)
    {
        if (Clean(input) is not { } h) return null;
        var i = _hosts.FindIndex(x => x.Equals(h, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) return _hosts[i];
        _hosts.Add(h);
        Save();
        return h;
    }

    /// <summary>Removes a stored host. False when it was not stored here.</summary>
    public bool Remove(string host)
    {
        if (_hosts.RemoveAll(x => x.Equals(host, StringComparison.OrdinalIgnoreCase)) == 0) return false;
        _aliases.Remove(host);
        Save();
        return true;
    }

    /// <summary>
    /// Removes the stored hosts that are this entry's name or address, and its friendly name. False when no host was stored here
    /// (the friendly name goes either way).
    /// </summary>
    public bool Remove(HostEntry e)
    {
        var names = _aliases.Keys.Where(e.Is).ToList();
        foreach (var k in names) _aliases.Remove(k);
        var removed = _hosts.RemoveAll(x => e.Is(x)) > 0;
        if (removed || names.Count > 0) Save();
        return removed;
    }

    /// <summary>
    /// The client's hosts first, then the ones added here. A stored name or address that belongs to a host the client
    /// knows joins that host's entry instead of listing the same machine twice.
    /// </summary>
    public List<HostEntry> Entries(IEnumerable<HostEntry> known)
    {
        var list = known.DistinctBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var h in _hosts)
            if (!list.Any(e => e.Is(h))) list.Add(new HostEntry(h));
        return list.Select(e => e with { Alias = AliasOf(e) }).ToList();
    }

    /// <summary>The client's own hosts first, then the ones added here, without repeats.</summary>
    public List<string> All(IEnumerable<string> known) => known.Concat(_hosts).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(new { hosts = _hosts, aliases = _aliases }, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { Log.Warn("hosts", "save failed", ("error", ex.Message)); }
    }
}
