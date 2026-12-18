using System;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// Sulake's room game furni, known by their classnames as their server classes are in Sulake's
/// furni data (github 80O/FurniData): <c>BattleBallTeamGateFurniture</c> (<c>bb_gate_*</c>),
/// <c>IceStormTeamGateFurniture</c> (<c>es_gate_*</c>), <c>TeamScoreCounterFurniture</c>
/// (<c>bb_score_*</c> and <c>es_score_*</c>, one class for both games) and
/// <c>BattleBallFloorFurniture</c> (<c>bb_patch1</c>). The colour is the classname's last letter;
/// the team numbers in that data's <c>customparams</c> agree (<c>bb_gate_r</c> "1,33",
/// <c>_g</c> "2,34", <c>_b</c> "3,35", <c>_y</c> "4,36"; <c>bb_score_r</c> "1" to <c>_y</c> "4").
/// Football's furni are known the same way: the goals (<c>fball_goal_*</c>, "1" to "4") and the
/// scoreboards (<c>fball_score_*</c>, "1,99" to "4,99"). A definition gets its game furni's logic
/// by its classname from <c>StockFurnitureLogics</c>, which lists these classes; their logics read
/// their team from it here.
/// </summary>
public static class GameFurniture
{
    /// <summary>A football goal's colour.</summary>
    public static bool TryParseFootballGoal(string className, out GameTeamType team) =>
        TryParseColourAfter(className, "fball_goal_", out team);

    /// <summary>A football scoreboard's colour.</summary>
    public static bool TryParseFootballScore(string className, out GameTeamType team) =>
        TryParseColourAfter(className, "fball_score_", out team);

    private static bool TryParseColourAfter(string className, string prefix, out GameTeamType team)
    {
        team = GameTeamType.None;

        return className.StartsWith(prefix, StringComparison.Ordinal)
            && TryParseColour(className[prefix.Length..], out team);
    }

    /// <summary>A team gate's team and the kind of team it puts players in.</summary>
    public static bool TryParseGate(string className, out GameTeamType team, out WiredTeamType type)
    {
        type = className.StartsWith("bb_gate_", StringComparison.Ordinal)
            ? WiredTeamType.BattleBanzai
            : WiredTeamType.Freeze;

        team = GameTeamType.None;

        return (
                className.StartsWith("bb_gate_", StringComparison.Ordinal)
                || className.StartsWith("es_gate_", StringComparison.Ordinal)
            ) && TryParseColour(className["xx_gate_".Length..], out team);
    }

    /// <summary>A team scoreboard's team.</summary>
    public static bool TryParseScore(string className, out GameTeamType team)
    {
        team = GameTeamType.None;

        return (
                className.StartsWith("bb_score_", StringComparison.Ordinal)
                || className.StartsWith("es_score_", StringComparison.Ordinal)
            ) && TryParseColour(className["xx_score_".Length..], out team);
    }

    private static bool TryParseColour(string colour, out GameTeamType team)
    {
        team = colour switch
        {
            "r" => GameTeamType.Red,
            "g" => GameTeamType.Green,
            "b" => GameTeamType.Blue,
            "y" => GameTeamType.Yellow,
            _ => GameTeamType.None,
        };

        return team != GameTeamType.None;
    }
}
