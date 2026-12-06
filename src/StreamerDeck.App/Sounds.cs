using System.Collections.Concurrent;
using NAudio.MediaFoundation;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using StreamerDeck.Core;

namespace StreamerDeck.App;

public enum Snd { Highlight, HighlightEnd, Enter, Back, Open, StreamStart, Startup }

/// <summary>A playing sound: decoded samples with a gain that can fade. It ends when the samples run out or a fade to silence is done.</summary>
sealed class Voice : ISampleProvider
{
    readonly float[] _data;
    readonly bool _loop;
    readonly object _sync = new();
    int _pos;
    float _gain, _target, _step;
    bool _end, _done;

    public Voice(float[] data, float gain, bool loop)
    {
        _data = data;
        _gain = _target = gain;
        _loop = loop;
    }

    public WaveFormat WaveFormat => Sounds.Format;
    public float Gain { get { lock (_sync) return _gain; } }
    public bool Done { get { lock (_sync) return _done; } }

    /// <summary>Moves the gain to <paramref name="to"/> over <paramref name="seconds"/>. With <paramref name="end"/> the voice ends once it gets there.</summary>
    public void Fade(float to, double seconds, bool end = false)
    {
        lock (_sync)
        {
            var n = seconds * Sounds.Rate * 2;
            _target = to;
            _end = end;
            _step = n < 1 ? float.MaxValue : (float)(Math.Abs(to - _gain) / n);
            if (end && _gain == to) _done = true;
        }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        lock (_sync)
        {
            var n = 0;
            while (n < count && !_done)
            {
                if (_pos >= _data.Length)
                {
                    if (!_loop || _data.Length == 0) { _done = true; break; }
                    _pos = 0;
                }
                if (_gain != _target)
                {
                    _gain = _gain < _target ? Math.Min(_gain + _step, _target) : Math.Max(_gain - _step, _target);
                    if (_end && _gain == _target) { _done = true; break; }
                }
                buffer[offset + n++] = _data[_pos++] * _gain;
            }
            return n;
        }
    }
}

/// <summary>
/// UI sounds and the background music, mixed in one stream on the Windows default output. The files are embedded in the exe,
/// decoded once at start up, and a missing file or output only means silence. Requests are recorded so tests can see them
/// without an audio device.
/// </summary>
public static class Sounds
{
    internal const int Rate = 48000;
    internal static readonly WaveFormat Format = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);

    /// <summary>The music stays at this level whatever the UI volume.</summary>
    public const float MusicGain = 0.04f;
    const double MusicFadeSeconds = 1.5;

    static readonly string[] Files = ["streamerdeck-start", "ui-highlight", "ui-highlight-end", "ui-enter", "ui-back", "ui-open", "stream-start", "bgm"];
    // Silence at the start of these files, so the sound begins with the action.
    static readonly Dictionary<string, double> Lead = new() { ["ui-enter"] = 0.17, ["ui-back"] = 0.20 };

    static readonly ConcurrentQueue<string> _recent = new();
    static readonly object _lock = new();
    static MixingSampleProvider? _mixer;
    static volatile Dictionary<string, float[]>? _sounds;
    static WaveOutEvent? _out;
    static string? _deviceId;
    static System.Threading.Timer? _watch;
    static Voice? _cursor, _connect, _music;
    static bool _nav = true, _musicOn = true, _wanted, _failed;
    static int _volume = 50, _count;

    static readonly TaskCompletionSource _startReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    static volatile float[]? _startSound;

    /// <summary>Completes when the start up sound can be played, or never will be.</summary>
    public static Task Ready => _mixer == null ? Task.CompletedTask : _startReady.Task;

    /// <summary>Gain of the UI sounds for a volume setting in percent.</summary>
    public static float Gain(int percent) => Math.Clamp(percent, 0, 100) / 100f;

    /// <summary>The names of the last sounds asked for, newest last. Recorded with or without an output.</summary>
    public static string[] Recent => [.. _recent];
    public static int Count => _count;
    public static bool MusicPlaying => _wanted && _musicOn;

    static string FileOf(Snd s) => s switch
    {
        Snd.Highlight => "ui-highlight",
        Snd.HighlightEnd => "ui-highlight-end",
        Snd.Enter => "ui-enter",
        Snd.Back => "ui-back",
        Snd.Open => "ui-open",
        Snd.Startup => "streamerdeck-start",
        _ => "stream-start",
    };

    /// <summary>The settings: UI sounds, background music, and the volume of the UI sounds in percent.</summary>
    public static void Configure(bool nav, bool music, int volume)
    {
        _nav = nav;
        _musicOn = music;
        _volume = volume;
        ApplyMusic(MusicFadeSeconds);
    }

    /// <summary>Opens the output and decodes the sounds in the background. Without a device (tests) requests are only recorded.</summary>
    public static void Start(bool device)
    {
        if (!device || _mixer != null) return;
        _mixer = new MixingSampleProvider(Format) { ReadFully = true };
        _ = Task.Run(Load);
    }

    static void Load()
    {
        var map = new Dictionary<string, float[]>();
        // The start up sound is first in the list and published alone, so the animation does not wait for the music.
        try
        {
            Open();
            MediaFoundationApi.Startup();
            if (Decode(Files[0]) is { } first) _startSound = map[Files[0]] = first;
        }
        finally { _startReady.TrySetResult(); }
        foreach (var name in Files.Skip(1))
            if (Decode(name) is { } data) map[name] = data;
        _sounds = map;
        ApplyMusic(MusicFadeSeconds);
        _watch = new System.Threading.Timer(_ => Watch(), null, 3000, 3000);
    }

    static float[]? Decode(string name)
    {
        using var res = typeof(Sounds).Assembly.GetManifestResourceStream($"Audio.{name}.mp3");
        if (res == null)
        {
            Log.Warn("audio", "sound file missing", ("name", name));
            return null;
        }
        try
        {
            using var reader = new StreamMediaFoundationReader(res);
            ISampleProvider sp = reader.ToSampleProvider();
            if (sp.WaveFormat.Channels == 1) sp = new MonoToStereoSampleProvider(sp);
            if (sp.WaveFormat.SampleRate != Rate) sp = new WdlResamplingSampleProvider(sp, Rate);
            var all = new List<float>();
            var buf = new float[Rate * 2];
            int n;
            while ((n = sp.Read(buf, 0, buf.Length)) > 0) all.AddRange(new ArraySegment<float>(buf, 0, n));
            if (Lead.TryGetValue(name, out var s)) all.RemoveRange(0, Math.Min((int)(s * Rate) * 2, all.Count));
            return [.. all];
        }
        catch (Exception ex)
        {
            Log.Warn("audio", "sound file not decoded", ("name", name), ("error", ex.Message));
            return null;
        }
    }

    static void Open()
    {
        lock (_lock)
        {
            _out?.Dispose();
            _out = null;
            WaveOutEvent? o = null;
            try
            {
                o = new WaveOutEvent { DesiredLatency = 100 };
                o.Init(new SampleToWaveProvider(_mixer!));
                o.Play();
                _out = o;
                _failed = false;
            }
            catch (Exception ex)
            {
                o?.Dispose();
                if (!_failed) Log.Warn("audio", "UI sound output not opened", ("error", ex.Message));
                _failed = true;
            }
            _deviceId = Audio.DefaultId(1);
        }
    }

    // The mixer keeps running on the device it was opened on, so a change of the default device needs a new output.
    static void Watch()
    {
        var id = Audio.DefaultId(1);
        if (_out != null && (id == null || id == _deviceId)) return;
        Open();
    }

    /// <summary>Plays a sound. UI sounds off silences all but the start up and opening sounds.</summary>
    public static void Play(Snd s)
    {
        if (s is not (Snd.Open or Snd.Startup) && !_nav) return;
        var name = FileOf(s);
        _recent.Enqueue(name);
        Interlocked.Increment(ref _count);
        while (_recent.Count > 20 && _recent.TryDequeue(out _)) { }
        var gain = Gain(_volume);
        var data = s == Snd.Startup ? _startSound : _sounds?.GetValueOrDefault(name);
        if (_mixer == null || gain <= 0 || data == null) return;
        var v = new Voice(data, gain, false);
        lock (_lock)
        {
            // Held directions restart the sound instead of stacking it.
            if (s is Snd.Highlight or Snd.HighlightEnd)
            {
                _cursor?.Fade(0, 0.004, end: true);
                _cursor = v;
            }
            else if (s == Snd.StreamStart) _connect = v;
        }
        _mixer.AddMixerInput(v);
    }

    /// <summary>The connecting sound fades out when the connecting screen goes away before it is over.</summary>
    public static void EndStreamStart()
    {
        lock (_lock)
        {
            _connect?.Fade(0, 0.4, end: true);
            _connect = null;
        }
    }

    /// <summary>The music is wanted (the frame is up and nothing streams) or not. It fades and keeps its place in the loop.</summary>
    public static void Music(bool on, double seconds = MusicFadeSeconds)
    {
        if (on == _wanted) return;
        _wanted = on;
        ApplyMusic(seconds);
    }

    static void ApplyMusic(double seconds)
    {
        if (_mixer == null || _sounds == null || !_sounds.TryGetValue("bgm", out var data)) return;
        var on = MusicPlaying;
        lock (_lock)
        {
            if (_music == null)
            {
                if (!on) return;
                _music = new Voice(data, 0, true);
                _mixer.AddMixerInput(_music);
            }
            _music.Fade(on ? MusicGain : 0, seconds);
        }
    }

    public static void Stop()
    {
        _watch?.Dispose();
        lock (_lock)
        {
            _out?.Dispose();
            _out = null;
        }
    }
}
