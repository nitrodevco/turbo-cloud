using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Outgoing.Room.Furniture;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// The HC Gate (<c>vip_gate</c>, "Only HCs can enter"): only Habbo Club members get through.
/// Anyone else's walk stops in front of it with <see cref="CustomUserNotificationType.VipGate"/>
/// ("To get through this gate you need to be a member of Habbo HC!"); room rights change nothing,
/// and pets and bots never pass. Nobody is
/// offered a use (its policy is <see cref="FurnitureUsageType.Nobody"/>), but the client sends a
/// double-click anyway, and a player who is not a member is told the same; for a member it does
/// nothing, so wired's Furni Is Used does not fire.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureClubGateLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurniturePassageGateLogic(stuffDataFactory, ctx)
{
    /// <summary>Its classname, which the gamedata import gives a new definition of it as its logic.</summary>
    public const string LOGIC_NAME = "vip_gate";

    // Every player's double-click reaches it, so that one who is not a member is told why.
    public override Task<bool> CanUseAsync(ActionContext ctx) => Task.FromResult(true);

    public override bool ReportsOwnUse() => true;

    public override bool Admits(IRoomAvatar avatar) =>
        avatar is IRoomPlayer player && player.HasHabboClubAt(UtcNow);

    public override Task TurnAwayAsync(IRoomAvatar avatar, CancellationToken ct) =>
        avatar is IRoomPlayer player ? RefuseAsync(player, ct) : Task.CompletedTask;

    public override Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct) =>
        GetAvatar(ctx) is IRoomPlayer player && !Admits(player)
            ? RefuseAsync(player, ct)
            : Task.CompletedTask;

    private Task RefuseAsync(IRoomPlayer player, CancellationToken ct) =>
        GrainFactory.SendComposerToPlayerAsync(
            player.PlayerId,
            new CustomUserNotificationMessageComposer { Code = CustomUserNotificationType.VipGate },
            ct
        );
}
