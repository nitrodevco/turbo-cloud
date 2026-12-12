namespace Turbo.Primitives.Furniture.Enums;

/// <summary>
/// What a wired highscore board counts, as Flash's <c>HighScoreDisplayWidget</c> numbers it:
/// best teams (one row per team, its best score), most wins, best scores (a new row every
/// game), fastest and longest time. The widget shows no caption for a board whose type is
/// <see cref="None"/>, which is what a board holds until its furni is placed.
/// </summary>
public enum HighscoreScoreType
{
    None = -1,
    PerTeam = 0,
    MostWins = 1,
    Classic = 2,
    FastestTime = 3,
    LongestTime = 4,
}
