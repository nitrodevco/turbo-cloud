namespace Turbo.Primitives.Furniture.Enums;

/// <summary>
/// How often a wired highscore board empties itself, as Flash's <c>HighScoreDisplayWidget</c>
/// numbers it; <see cref="None"/> is a board not placed yet, which shows no caption. Sulake's furni data names a board <c>highscore_&lt;kind&gt;*&lt;clear type + 1&gt;</c>.
/// </summary>
public enum HighscoreClearType
{
    None = -1,
    Never = 0,
    Daily = 1,
    Weekly = 2,
    Monthly = 3,
}
