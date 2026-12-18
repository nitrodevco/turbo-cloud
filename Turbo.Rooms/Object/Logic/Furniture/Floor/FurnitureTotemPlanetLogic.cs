using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Inventory;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A totem's planet (<c>totem_planet</c>, "Cosmic powers lie within..."; the Jungle Totem Head): a
/// use steps it through the moon, the sun and the earth, until it tops a totem in one of its
/// combinations (<see cref="TotemEffects"/>). Then its owner's use leaves it as it is and gives
/// them one use of that effect, which they wear at once; while they have it running, another use
/// only puts it on again. It is theirs as any effect is, so the furni must be too: one lent by the
/// Builders Club or placed by wired gives nothing. Anyone else with rights steps the planet on.
/// </summary>
[RoomObjectLogic(LOGIC_NAME, NeedsCustomParams = true)]
public class FurnitureTotemPlanetLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureTotemPieceLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "totem_planet";

    private readonly IReadOnlyDictionary<(int Legs, int Head, int Planet), int> _effects =
        TotemEffects.Of(ctx.Definition);

    // Its owner's, whatever their rights in the room it stands in; stepping it on takes rights.
    public override async Task<bool> CanUseAsync(ActionContext ctx) =>
        EffectFor(ctx) is not null || await base.CanUseAsync(ctx);

    public override Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct) =>
        EffectFor(ctx) is { } effectId
            ? GiveAsync(ctx, effectId, ct)
            : base.OnUseAsync(ctx, param, ct);

    /// <summary>The effect a use by this player gives, or null.</summary>
    private int? EffectFor(ActionContext ctx) =>
        ctx.Origin == ActionOrigin.Player
        && IsOwnedOutrightBy(ctx)
        && Under<FurnitureTotemHeadLogic>() is { } head
        && head.Under<FurnitureTotemLegLogic>() is { } legs
        && _effects.TryGetValue((legs.GetState(), head.GetState(), GetState()), out var effectId)
            ? effectId
            : null;

    private async Task GiveAsync(ActionContext ctx, int effectId, CancellationToken ct)
    {
        var effects = GrainFactory.GetPlayerEffectGrain(ctx.PlayerId);
        var isRunning = (await effects.GetEffectsAsync(ct)).Any(x =>
            x.Type == effectId && (x.IsPermanent || x.SecondsLeftIfActive > 0)
        );

        // One that is not running is given first, so the totem never uses up a copy of theirs.
        if (!isRunning)
        {
            var result = await effects.GiveEffectAsync(
                effectId,
                AvatarEffectSubTypes.EFFECT,
                copies: 1,
                permanent: false,
                ct
            );

            if (result != EffectGrantResult.Granted)
            {
                Logger.LogInformation(
                    "Totem {ItemId} ({Definition}) in room {RoomId} did not give effect {EffectId} to player {PlayerId}: {Result}",
                    _ctx.ObjectId,
                    _ctx.Definition.Name,
                    _ctx.RoomId,
                    effectId,
                    ctx.PlayerId,
                    result
                );

                return;
            }
        }

        // Awaited, so that a second click finds the effect running and is not given another. It
        // ends in a tell to the presence, which does not wait for this room.
        if (isRunning)
            await effects.SelectEffectAsync(effectId, ct);
        else
            await effects.ActivateEffectAsync(effectId, ct);
    }
}
