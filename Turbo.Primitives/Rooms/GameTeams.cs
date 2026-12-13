using System.Collections.Immutable;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Primitives.Rooms;

/// <summary>The four teams of a room game, in the order the client lists them.</summary>
public static class GameTeams
{
    public static readonly ImmutableArray<GameTeamType> All =
    [
        GameTeamType.Red,
        GameTeamType.Green,
        GameTeamType.Blue,
        GameTeamType.Yellow,
    ];
}
