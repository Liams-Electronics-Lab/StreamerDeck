using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace StreamerDeck.App;

/// <summary>
/// A virtual Xbox 360 pad on this PC (ViGEmBus), used only to send one Guide press to the stream: StreamerDeck cannot
/// inject a button into Moonlight any other way. It is plugged in for that one press and removed straight after, so the
/// host never keeps a second pad (a player slot a multiplayer game would count). The owner does the timing.
/// </summary>
public sealed class VirtualPad : IDisposable
{
    ViGEmClient? _client;
    IXbox360Controller? _pad;

    public bool Connected => _pad != null;

    /// <summary>Plugs the pad in. True when it was not plugged in before.</summary>
    public bool Connect()
    {
        if (_pad != null) return false;
        _client = new ViGEmClient();
        _pad = _client.CreateXbox360Controller();
        _pad.AutoSubmitReport = false;
        _pad.Connect();
        return true;
    }

    public async Task PressGuideAsync(int holdMs)
    {
        var pad = _pad ?? throw new InvalidOperationException("virtual pad not connected");
        pad.SetButtonState(Xbox360Button.Guide, true);
        pad.SubmitReport();
        await Task.Delay(holdMs);
        pad.SetButtonState(Xbox360Button.Guide, false);
        pad.SubmitReport();
    }

    public void Disconnect()
    {
        _pad?.Disconnect();
        _pad = null;
        _client?.Dispose();
        _client = null;
    }

    public void Dispose() => Disconnect();
}
