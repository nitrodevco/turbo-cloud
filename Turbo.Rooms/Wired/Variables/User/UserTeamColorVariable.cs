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
public sealed class UserTeamColorVariable(RoomGrain roomGrain) : UserTeamVariable(roomGrain)
{
    protected override string VariableName => "@team.color";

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
}
