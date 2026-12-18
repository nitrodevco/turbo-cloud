using System;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// Habbo's room game furni, known by their classnames: the team gates (<c>bb_gate_*</c>,
/// <c>es_gate_*</c>), the team scoreboards (<c>bb_score_*</c>, <c>es_score_*</c>) and football's
/// goals and scoreboards (<c>fball_goal_*</c>, <c>fball_score_*</c>). The colour is the
/// classname's last letter, and the team numbers in Habbo's furnidata (<c>customparams</c>, kept
/// in <c>habbo_furniture</c>) agree: <c>bb_gate_r</c> "1,33" to <c>_y</c> "4,36" (the team, then
/// its effect; <c>es_gate_*</c> "1,40" to "4,43"), "1" to "4" for the scoreboards and goals, and
/// <c>fball_score_r</c> "1,99" to <c>_y</c> "4,99". A definition gets its game furni's logic by
/// its classname from <c>StockFurnitureLogics</c>; their logics read their team from it here.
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
