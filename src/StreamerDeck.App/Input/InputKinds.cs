namespace StreamerDeck.App.Input;

/// <summary>Xbox is the One and Series family; Xbox360 and Generic share their legends.</summary>
public enum InputKind { Keyboard, Xbox, PlayStation4, PlayStation5, Generic, Xbox360, PlayStation3 }

public static class InputKinds
{
    const int Sony = 0x054C;

    /// <summary>A pad read outside XInput, by its USB vendor and product id.</summary>
    public static InputKind From(int vendor, int product) => (vendor, product) switch
    {
        (Sony, 0x0268) => InputKind.PlayStation3,
        (Sony, 0x05C4 or 0x09CC or 0x0BA0) => InputKind.PlayStation4, // DualShock 4, both revisions and the wireless adapter
        (Sony, 0x0CE6 or 0x0DF2) => InputKind.PlayStation5,           // DualSense, DualSense Edge
        _ => InputKind.Generic,
    };

    /// <summary>
    /// A pad read through XInput, by the ids XInputGetCapabilitiesEx gives. Unknown ids (zeros when the call is missing)
    /// count as the current Xbox family, since that is what XInput pads mostly are.
    /// </summary>
    public static InputKind FromXInput(int vendor, int product) => (vendor, product) switch
    {
        (0, 0) => InputKind.Xbox,
        (0x045E, 0x028E or 0x028F or 0x0291 or 0x02A1 or 0x0719) => InputKind.Xbox360,
        (0x045E, _) => InputKind.Xbox,
        _ => InputKind.Generic,
    };

    /// <summary>
    /// A new button or a new left stick direction. Releases, held input and stick drift do not count, so an idle pad
    /// cannot take over from the keyboard.
    /// </summary>
    public static bool IsInput(PadState prev, PadState cur) =>
        (cur.Buttons & ~prev.Buttons) != 0 || GestureEngine.Direction(cur) is { } dir && dir != GestureEngine.Direction(prev);
}
