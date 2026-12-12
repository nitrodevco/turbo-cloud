using System;
using System.Collections.Frozen;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// Sulake's room game furni, known by their classnames as their server classes are in Sulake's
/// furni data (github 80O/FurniData): <c>BattleBallTeamGateFurniture</c> (<c>bb_gate_*</c>),
/// <c>IceStormTeamGateFurniture</c> (<c>es_gate_*</c>), <c>TeamScoreCounterFurniture</c>
/// (<c>bb_score_*</c> and <c>es_score_*</c>, one class for both games) and
/// <c>BattleBallFloorFurniture</c> (<c>bb_patch1</c>) and <c>BattleBallPuckFurniture</c> (<c>bb_puck</c>). The colour is the classname's last letter;
/// the team numbers in that data's <c>customparams</c> agree (<c>bb_gate_r</c> "1,33",
/// <c>_g</c> "2,34", <c>_b</c> "3,35", <c>_y</c> "4,36"; <c>bb_score_r</c> "1" to <c>_y</c> "4").
/// Football's furni are known the same way: the balls (<c>fball_ball</c>, <c>fball_ball2</c> to
/// <c>6</c>), the goals (<c>fball_goal_*</c>, "1" to "4") and the scoreboards
/// (<c>fball_score_*</c>, "1,99" to "4,99"). The football gate is not here: its logic comes
/// from its client logic, <c>furniture_clothing_change</c> (a definition a hotel had:
/// <c>MapClothingChangeLogic</c>).
/// </summary>
public static class GameFurniture
{
    /// <summary>The logic of a game furni's classname, or null for any other furni.</summary>
    public static string? LogicOf(string className)
    {
        if (className == FurnitureBattleBanzaiTileLogic.CLASSNAME)
            return FurnitureBattleBanzaiTileLogic.LOGIC_NAME;

        if (className == FurnitureBattleBanzaiPuckLogic.CLASSNAME)
            return FurnitureBattleBanzaiPuckLogic.LOGIC_NAME;

        if (
            className
            is FurnitureBattleBanzaiPyramidLogic.CLASSNAME
                or FurnitureBattleBanzaiPyramidLogic.GEYSER_CLASSNAME
        )
            return FurnitureBattleBanzaiPyramidLogic.LOGIC_NAME;

        if (FurnitureBattleBanzaiSphereLogic.CLASSNAMES.Contains(className))
            return FurnitureBattleBanzaiSphereLogic.LOGIC_NAME;

        if (TryParseGate(className, out _, out _))
            return FurnitureTeamGateLogic.LOGIC_NAME;

        if (TryParseScore(className, out _))
            return FurnitureTeamScoreLogic.LOGIC_NAME;

        if (className == FurnitureFreezeTileLogic.CLASSNAME)
            return FurnitureFreezeTileLogic.LOGIC_NAME;

        if (className == FurnitureFreezeBlockLogic.CLASSNAME)
            return FurnitureFreezeBlockLogic.LOGIC_NAME;

        if (className == FurnitureFreezeExitLogic.CLASSNAME)
            return FurnitureFreezeExitLogic.LOGIC_NAME;

        if (TAG_FIELDS.Contains(className))
            return FurnitureTagFieldLogic.LOGIC_NAME;

        if (TAG_POLES.Contains(className))
            return FurnitureTagPoleLogic.LOGIC_NAME;

        if (IsFootball(className))
            return FurnitureFootballLogic.LOGIC_NAME;

        if (className == FurnitureHockeyPuckLogic.CLASSNAME)
            return FurnitureHockeyPuckLogic.LOGIC_NAME;

        if (className == FurnitureHockeyScoreLogic.CLASSNAME)
            return FurnitureHockeyScoreLogic.LOGIC_NAME;

        if (TryParseFootballGoal(className, out _))
            return FurnitureFootballGoalLogic.LOGIC_NAME;

        if (TryParseFootballScore(className, out _))
            return FurnitureFootballScoreLogic.LOGIC_NAME;

        return null;
    }

    /// <summary>A football: <c>fball_ball</c>, or that name with a number after it.</summary>
    public static bool IsFootball(string className) =>
        className.StartsWith(FOOTBALL, StringComparison.Ordinal)
        && className.AsSpan(FOOTBALL.Length).IndexOfAnyExceptInRange('0', '9') < 0;

    /// <summary>A football goal's colour.</summary>
    public static bool TryParseFootballGoal(string className, out GameTeamType team) =>
        TryParseColourAfter(className, "fball_goal_", out team);

    /// <summary>A football scoreboard's colour.</summary>
    public static bool TryParseFootballScore(string className, out GameTeamType team) =>
        TryParseColourAfter(className, "fball_score_", out team);

    private const string FOOTBALL = "fball_ball";

    /// <summary>The fields of ice tag, roller skating and bunny run.</summary>
    private static readonly FrozenSet<string> TAG_FIELDS = FrozenSet.Create(
        StringComparer.Ordinal,
        "es_skating_ice",
        "val11_floor",
        "easter11_grasspatch"
    );

    /// <summary>The poles of ice tag and bunny run.</summary>
    private static readonly FrozenSet<string> TAG_POLES = FrozenSet.Create(
        StringComparer.Ordinal,
        "es_tagging",
        "easter11_tag"
    );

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
