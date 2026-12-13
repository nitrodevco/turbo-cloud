using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Wired.Variables.User;

/// <summary>
/// The furni in this room the player arrived in, when one sent them: the far half of the
/// teleporter pair they stepped into, or the hopper they hopped out of. It is not "always
/// available", so a player who came in any other way does not hold it, which is how a stack
/// tells which door someone used.
/// </summary>
public sealed class UserRoomEntryTeleportIdVariable(RoomGrain roomGrain)
    : UserVariable<IRoomPlayer>(roomGrain)
{
    protected override string VariableName => "@room_entry.teleport_id";

    protected override WiredVariableGroupSubBandType SubBandType =>
        WiredVariableGroupSubBandType.Meta;

    protected override ushort Order => 20;

    protected override WiredVariableFlags Flags => WiredVariableFlags.HasValue;

    protected override bool TryGetValueForAvatar(IRoomPlayer avatar, out WiredVariableValue value)
    {
        value = WiredVariableValue.Parse(avatar.RoomEntry.TeleportId);

        return avatar.RoomEntry.TeleportId != 0;
    }
}
