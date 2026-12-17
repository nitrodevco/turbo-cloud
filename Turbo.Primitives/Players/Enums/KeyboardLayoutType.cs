namespace Turbo.Primitives.Players.Enums;

/// <summary>
/// The keyboard the player says they type on, as SetKeyboardLayout and AccountPreferences number
/// it. The client lays its movement keys out by it; the server only keeps it.
/// </summary>
public enum KeyboardLayoutType
{
    Qwerty = 0,
    Azerty = 1,
    Qwertz = 2,
}
