using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace StreamerDeck.Core;

/// <summary>A game streaming host found on the network. <see cref="Name"/> is the name it announces, usually the machine name.</summary>
public sealed record FoundHost(string Name, string Address, int Port);

/// <summary>
/// Finds Apollo, Sunshine and GeForce Experience hosts, which announce `_nvstream._tcp` over multicast DNS. Moonlight's own
/// discovery is not reachable from its command line, so this asks the network directly.
/// </summary>
public static class Mdns
{
    public const string Service = "_nvstream._tcp.local";
    public const int DefaultPort = 47989;

    const ushort A = 1, Ptr = 12, Srv = 33;
    static readonly IPEndPoint Group = new(IPAddress.Parse("224.0.0.251"), 5353);

    /// <summary>One question of the given record type.</summary>
    public static byte[] Query(string name, ushort type)
    {
        var buf = new List<byte> { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var label in name.Split('.'))
        {
            var b = Encoding.UTF8.GetBytes(label);
            buf.Add((byte)b.Length);
            buf.AddRange(b);
        }
        buf.AddRange([0, (byte)(type >> 8), (byte)type, 0, 1]);
        return [.. buf];
    }

    /// <summary>Collects the answers of any number of packets and says which hosts they add up to.</summary>
    public sealed class Browser
    {
        readonly object _lock = new();
        readonly List<string> _instances = [];
        readonly Dictionary<string, (string Target, int Port)> _srv = new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, string> _addr = new(StringComparer.OrdinalIgnoreCase);

        public void Add(byte[] p)
        {
            lock (_lock) Parse(p);
        }

        void Parse(byte[] p)
        {
            // Header: id, flags, then the counts of questions, answers, authority and additional records.
            if (p.Length < 12 || (p[2] & 0x80) == 0) return;
            int qd = U16(p, 4), rr = U16(p, 6) + U16(p, 8) + U16(p, 10), i = 12;
            for (var q = 0; q < qd; q++)
            {
                if (ReadName(p, ref i) == null) return;
                i += 4;
            }
            for (var r = 0; r < rr; r++)
            {
                if (ReadName(p, ref i) is not { } name || i + 10 > p.Length) return;
                int type = U16(p, i), len = U16(p, i + 8), at = i + 10, end = at + len;
                if (end > p.Length) return;
                switch (type)
                {
                    case Ptr when name.Equals(Service, StringComparison.OrdinalIgnoreCase):
                        var j = at;
                        if (ReadName(p, ref j) is { } inst && !_instances.Contains(inst, StringComparer.OrdinalIgnoreCase)) _instances.Add(inst);
                        break;
                    case Srv when len >= 7:
                        j = at + 6;
                        if (ReadName(p, ref j) is { } target) _srv[name] = (target, U16(p, at + 4));
                        break;
                    case A when len == 4:
                        _addr.TryAdd(name, $"{p[at]}.{p[at + 1]}.{p[at + 2]}.{p[at + 3]}");
                        break;
                }
                i = end;
            }
        }

        /// <summary>The instances that answered, with an address. Hosts that gave no IPv4 address are left out.</summary>
        public List<FoundHost> Hosts()
        {
            lock (_lock)
            {
                var list = new List<FoundHost>();
                foreach (var inst in _instances)
                {
                    if (!_srv.TryGetValue(inst, out var s) || !_addr.TryGetValue(s.Target, out var ip)) continue;
                    var name = inst.EndsWith("." + Service, StringComparison.OrdinalIgnoreCase) ? inst[..^(Service.Length + 1)] : inst;
                    if (!list.Any(h => h.Address == ip)) list.Add(new FoundHost(name, ip, s.Port));
                }
                return list;
            }
        }

        /// <summary>Questions for what the answers so far left out: the SRV record of an instance, and the address of its target.</summary>
        public List<byte[]> FollowUps()
        {
            lock (_lock)
            {
                var list = new List<byte[]>();
                foreach (var inst in _instances)
                {
                    if (!_srv.TryGetValue(inst, out var s)) list.Add(Query(inst, Srv));
                    else if (!_addr.ContainsKey(s.Target)) list.Add(Query(s.Target, A));
                }
                return list;
            }
        }
    }

    static int U16(byte[] p, int i) => p[i] << 8 | p[i + 1];

    /// <summary>A possibly compressed name starting at <paramref name="pos"/>; moves <paramref name="pos"/> past it. Null when malformed.</summary>
    static string? ReadName(byte[] p, ref int pos)
    {
        var sb = new StringBuilder();
        int i = pos, hops = 0;
        var jumped = false;
        while (true)
        {
            if (i >= p.Length) return null;
            int n = p[i];
            if (n == 0)
            {
                if (!jumped) pos = i + 1;
                return sb.ToString();
            }
            if ((n & 0xC0) == 0xC0)
            {
                if (i + 1 >= p.Length || ++hops > 16) return null;
                if (!jumped) pos = i + 2;
                jumped = true;
                i = (n & 0x3F) << 8 | p[i + 1];
                continue;
            }
            if ((n & 0xC0) != 0 || i + 1 + n > p.Length) return null;
            if (sb.Length > 0) sb.Append('.');
            sb.Append(Encoding.UTF8.GetString(p, i + 1, n));
            i += 1 + n;
        }
    }

    /// <summary>
    /// Asks every network adapter that is up and returns what answered within <paramref name="time"/>. The questions leave from
    /// a port other than 5353, so hosts answer straight back and the Windows DNS client keeps its own use of that port.
    /// </summary>
    public static async Task<List<FoundHost>> ScanAsync(TimeSpan time, CancellationToken ct = default)
    {
        var browser = new Browser();
        var socks = new List<UdpClient>();
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up || !ni.SupportsMulticast || ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            foreach (var ua in ni.GetIPProperties().UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork))
            {
                try
                {
                    var c = new UdpClient(new IPEndPoint(ua.Address, 0));
                    c.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, ua.Address.GetAddressBytes());
                    // Without this an ICMP port unreachable for an earlier packet ends the next receive with an error.
                    if (OperatingSystem.IsWindows()) c.Client.IOControl(-1744830452, [0], null);
                    socks.Add(c);
                }
                catch (SocketException ex) { Log.Warn("mdns", "adapter skipped", ("address", ua.Address), ("error", ex.Message)); }
            }
        }
        Log.Info("mdns", "scan", ("sockets", socks.Count));

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(time);
        var receivers = socks.Select(c => ReceiveAsync(c, browser, cts.Token)).ToList();
        try
        {
            while (!cts.IsCancellationRequested)
            {
                var questions = browser.FollowUps();
                questions.Insert(0, Query(Service, Ptr));
                foreach (var c in socks)
                    foreach (var q in questions)
                        await c.SendAsync(q, q.Length, Group);
                await Task.Delay(1000, cts.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (SocketException ex) { Log.Warn("mdns", "send failed", ("error", ex.Message)); }
        cts.Cancel();
        await Task.WhenAll(receivers);
        foreach (var c in socks) c.Dispose();
        var hosts = browser.Hosts();
        Log.Info("mdns", "scan done", ("found", hosts.Count));
        return hosts;
    }

    static async Task ReceiveAsync(UdpClient c, Browser b, CancellationToken ct)
    {
        try
        {
            while (true) b.Add((await c.ReceiveAsync(ct)).Buffer);
        }
        catch (OperationCanceledException) { }
        catch (SocketException) { }
    }
}
