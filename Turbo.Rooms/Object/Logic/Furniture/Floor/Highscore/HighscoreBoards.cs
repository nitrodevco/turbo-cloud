using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.StuffData;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Highscore;

/// <summary>
/// The wired highscore boards and how a game's result is written to one. The kinds are
/// <see cref="HighscoreScoreType"/> and the periods <see cref="HighscoreClearType"/>; Sulake's
/// furni data names a board <c>highscore_&lt;kind&gt;*&lt;clear type + 1&gt;</c>.
/// </summary>
public static class HighscoreBoards
{
    public const string LOGIC_NAME = "highscore";

    /// <summary>The rows a board keeps.</summary>
    public const int MAX_ENTRIES = 50;

    private static readonly Dictionary<string, HighscoreScoreType> SCORE_TYPE_BY_KIND = new(
        StringComparer.Ordinal
    )
    {
        ["highscore_perteam"] = HighscoreScoreType.PerTeam,
        ["highscore_mostwin"] = HighscoreScoreType.MostWins,
        ["highscore_classic"] = HighscoreScoreType.Classic,
        ["highscore_fastesttime"] = HighscoreScoreType.FastestTime,
        ["highscore_longesttime"] = HighscoreScoreType.LongestTime,
    };

    /// <summary>The kind and clear type a classname names, such as <c>highscore_perteam*2</c>.</summary>
    public static bool TryParse(
        string classname,
        out HighscoreScoreType scoreType,
        out HighscoreClearType clearType
    )
    {
        clearType = HighscoreClearType.Never;

        var star = classname.IndexOf('*');
        var kind = star < 0 ? classname : classname[..star];

        if (!SCORE_TYPE_BY_KIND.TryGetValue(kind, out scoreType))
        {
            scoreType = HighscoreScoreType.None;

            return false;
        }

        if (
            star >= 0
            && int.TryParse(
                classname.AsSpan(star + 1),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var variant
            )
        )
            clearType = (HighscoreClearType)
                Math.Clamp(
                    variant - 1,
                    (int)HighscoreClearType.Never,
                    (int)HighscoreClearType.Monthly
                );

        return true;
    }

    /// <summary>When the period a board of this clear type is in at <paramref name="now"/> began.</summary>
    public static long PeriodStart(HighscoreClearType clearType, DateTimeOffset now)
    {
        var day = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);

        return clearType switch
        {
            HighscoreClearType.Daily => day.ToUnixTimeSeconds(),
            HighscoreClearType.Weekly => day.AddDays(-(((int)day.DayOfWeek + 6) % 7))
                .ToUnixTimeSeconds(),
            HighscoreClearType.Monthly => new DateTimeOffset(
                day.Year,
                day.Month,
                1,
                0,
                0,
                0,
                TimeSpan.Zero
            ).ToUnixTimeSeconds(),
            _ => 0,
        };
    }

    /// <summary>
    /// The rows after a game: <paramref name="teams"/> are the teams that played, each with its
    /// score and players; the winners are those with the best score above zero. A row is a set of
    /// players, so the same players on another team colour share it.
    /// </summary>
    public static List<HighscoreEntry> Record(
        HighscoreScoreType scoreType,
        IReadOnlyList<HighscoreEntry> rows,
        IReadOnlyList<(int Score, IReadOnlyList<string> Users)> teams,
        int seconds
    )
    {
        var result = rows.Select(Copy).ToList();
        var played = teams
            .Where(team => team.Users.Count > 0)
            .Select(team => (team.Score, Users: team.Users.Order(StringComparer.Ordinal).ToList()))
            .ToList();

        if (played.Count == 0)
            return result;

        var best = played.Max(team => team.Score);
        var winners = played.Where(team => best > 0 && team.Score == best).ToList();

        switch (scoreType)
        {
            case HighscoreScoreType.PerTeam:
                foreach (var (score, users) in played.Where(team => team.Score > 0))
                {
                    if (Find(result, users) is { } row)
                        row.Score = Math.Max(row.Score, score);
                    else
                        result.Add(new HighscoreEntry { Score = score, Users = users });
                }

                break;
            case HighscoreScoreType.MostWins:
                foreach (var (_, users) in winners)
                {
                    if (Find(result, users) is { } row)
                        row.Score++;
                    else
                        result.Add(new HighscoreEntry { Score = 1, Users = users });
                }

                break;
            case HighscoreScoreType.Classic:
                foreach (var (score, users) in played.Where(team => team.Score > 0))
                    result.Add(new HighscoreEntry { Score = score, Users = users });

                break;
            case HighscoreScoreType.FastestTime:
            case HighscoreScoreType.LongestTime:
                foreach (var (_, users) in winners)
                {
                    if (Find(result, users) is not { } row)
                        result.Add(new HighscoreEntry { Score = seconds, Users = users });
                    else if (scoreType == HighscoreScoreType.FastestTime)
                        row.Score = Math.Min(row.Score, seconds);
                    else
                        row.Score = Math.Max(row.Score, seconds);
                }

                break;
        }

        var ordered =
            scoreType == HighscoreScoreType.FastestTime
                ? result.OrderBy(row => row.Score)
                : result.OrderByDescending(row => row.Score);

        return [.. ordered.Take(MAX_ENTRIES)];
    }

    private static HighscoreEntry? Find(List<HighscoreEntry> rows, List<string> users) =>
        rows.FirstOrDefault(row =>
            row.Users.Order(StringComparer.Ordinal).SequenceEqual(users, StringComparer.Ordinal)
        );

    private static HighscoreEntry Copy(HighscoreEntry row) =>
        new() { Score = row.Score, Users = [.. row.Users] };
}
