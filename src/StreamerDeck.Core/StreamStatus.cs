namespace StreamerDeck.Core;

public enum StreamPhase { Status, Connected, Failed }

public readonly record struct StreamUpdate(StreamPhase Phase, string Text);

/// <summary>Turns the lines Moonlight prints while it connects into the message shown on the connecting screen.</summary>
public static class StreamStatus
{
    // The parts of the connection Moonlight names, as in "Initializing audio stream..." and "Starting RTSP handshake...".
    static readonly string[] Verbs = ["Initializing ", "Starting "];
    static readonly string[] Parts = ["platform", "audio stream", "control stream", "video stream", "input stream", "RTSP handshake"];

    /// <summary>Null for a line that says nothing about the connection.</summary>
    public static StreamUpdate? Parse(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        foreach (var verb in Verbs)
            foreach (var part in Parts)
            {
                var key = verb + part;
                var at = line.IndexOf(key, StringComparison.OrdinalIgnoreCase);
                if (at < 0) continue;
                if (line.IndexOf("fail", at, StringComparison.OrdinalIgnoreCase) >= 0) return new(StreamPhase.Failed, Clean(line[at..]));
                return new(StreamPhase.Status, line.Substring(at, key.Length) + "...");
            }
        // The stream is up once the host's first packets arrive; the stream window follows.
        if (Has(line, "Received first video packet") || Has(line, "Received first audio packet")) return new(StreamPhase.Connected, "Connected");
        if (Has(line, "Launch response") || Has(line, "Establishing connection")) return new(StreamPhase.Status, "Establishing connection to PC...");
        if (IsTermination(line) || Has(line, "Connection failed") || Has(line, "Unable to connect"))
            return new(StreamPhase.Failed, Clean(line));
        return null;
    }

    /// <summary>The line Moonlight logs when a stream ends from the other side, graceful or not (<c>Connection terminated: CODE</c>).</summary>
    public static bool IsTermination(string? line) => line != null && Has(line, "Connection terminated");

    static bool Has(string line, string s) => line.Contains(s, StringComparison.OrdinalIgnoreCase);

    // Moonlight prefixes each line with "00:00:04 - SDL Info (0): " or "00:00:04 - Qt Info: "; the message is what follows.
    static readonly System.Text.RegularExpressions.Regex Prefix = new(@"^\d\d:\d\d:\d\d - [A-Za-z]+( [A-Za-z]+)?( \(\d+\))?: ");

    static string Clean(string s)
    {
        s = Prefix.Replace(s.Trim(), "");
        s = string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return s.Length <= 100 ? s : s[..99] + "...";
    }
}
