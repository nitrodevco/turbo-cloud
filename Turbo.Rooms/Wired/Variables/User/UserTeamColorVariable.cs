using System;
using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Wired.Variables.User;

/// <summary>The game team the player is on, by its colour; not held while they are on none.</summary>
public sealed class UserTeamColorVariable(RoomGrain roomGrain)
    : UserValueVariable<IRoomAvatar>(roomGrain)
{
    protected override string VariableName => "@team.color";

    protected override WiredVariableGroupSubBandType SubBandType =>
        WiredVariableGroupSubBandType.Meta;

    protected override ushort Order => 140;

    protected override WiredVariableFlags Flags =>
        WiredVariableFlags.HasValue | WiredVariableFlags.HasTextConnector;

    protected override Dictionary<WiredVariableValue, string> GetTextConnectors() =>
        // Habbo labels the four teams only (hhus, WIN63-202610121709).
        Enum.GetValues<GameTeamType>()
            .Where(v => v != GameTeamType.None)
            .ToDictionary(v => WiredVariableValue.Parse((int)v), v => v.ToString());

    protected override WiredVariableValue GetValueForAvatar(IRoomAvatar avatar) =>
        WiredVariableValue.Parse((int)GameSystem.GetTeam(avatar.ObjectId));

    // Held only while the player is on a team: the official client lists no team variables for
    // an avatar who is on none. A bot on a team holds them as a Habbo
    // does (seen on Habbo 2026-12-14, qlab-ctx11 j5: a bot put on blue read colour 3, type 4,
    // score 0).
    protected override bool TryGetAvatarForKey(
        in WiredVariableKey key,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IRoomAvatar? avatar
    ) =>
        base.TryGetAvatarForKey(key, out avatar)
        && GameSystem.GetTeam(avatar.ObjectId) != GameTeamType.None;
}
