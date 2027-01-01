using System.Diagnostics.CodeAnalysis;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Wired.Variables.User;

/// <summary>
/// The <c>@team.*</c> variables: held only while the avatar is on a team (the official client
/// lists none of them for one who is on none). A bot on a team holds them as a Habbo does (seen on
/// Habbo 2026-12-14, qlab-ctx11 j5: a bot put on blue read colour 3, type 4, score 0).
/// </summary>
public abstract class UserTeamVariable(RoomGrain roomGrain)
    : UserValueVariable<IRoomAvatar>(roomGrain)
{
    protected sealed override WiredVariableGroupSubBandType SubBandType =>
        WiredVariableGroupSubBandType.Meta;

    protected sealed override bool TryGetAvatarForKey(
        in WiredVariableKey key,
        [NotNullWhen(true)] out IRoomAvatar? avatar
    ) =>
        base.TryGetAvatarForKey(key, out avatar)
        && GameSystem.GetTeam(avatar.ObjectId) != GameTeamType.None;
}
