namespace Turbo.Primitives.Furniture;

/// <summary>
/// Where each value of a Room Area Hider's int data stands, as the client reads them: the state
/// (<see cref="SwitchStates"/>), the area's root tile and size, and its three options.
/// </summary>
public static class AreaHideValues
{
    public const int STATE = 0;
    public const int ROOT_X = 1;
    public const int ROOT_Y = 2;
    public const int WIDTH = 3;
    public const int LENGTH = 4;
    public const int INVISIBILITY = 5;
    public const int WALL_ITEMS = 6;
    public const int INVERT = 7;

    /// <summary>How many values there are.</summary>
    public const int COUNT = INVERT + 1;
}
