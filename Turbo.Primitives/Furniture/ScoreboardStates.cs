namespace Turbo.Primitives.Furniture;

/// <summary>
/// The scoreboards counted by hand (the football and hockey ones), as the client's
/// <c>FurnitureHockeyScoreLogic</c> has them: the state is the score shown, and a click's
/// parameter says which way it goes.
/// </summary>
public static class ScoreboardStates
{
    /// <summary>The hockey board switched off, showing nothing.</summary>
    public const int OFF = -1;

    /// <summary>The highest score a board shows; one more goes round to 0.</summary>
    public const int MAX_SCORE = 99;

    /// <summary>The use parameter of a click on the board's down arrow.</summary>
    public const int USE_DECREASE = 1;

    /// <summary>The use parameter of a click on the board's up arrow.</summary>
    public const int USE_INCREASE = 2;
}
