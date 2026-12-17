namespace Turbo.Primitives.Furniture;

/// <summary>
/// Achievement resolution furni state values as the client reads them
/// (<c>FurnitureAchievementResolutionLogic</c>): it asks the server on a click in the first two,
/// and draws the badge, and opens the engraving, in the third; in the last it says the time ran out.
/// </summary>
public static class ResolutionStates
{
    public const int NOT_STARTED = 0;
    public const int IN_PROGRESS = 1;
    public const int ACHIEVED = 2;
    public const int FAILED = 3;
}
