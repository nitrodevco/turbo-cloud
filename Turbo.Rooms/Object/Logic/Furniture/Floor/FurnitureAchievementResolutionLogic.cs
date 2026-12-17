using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Achievements.Grains;
using Turbo.Primitives.Achievements.Orleans;
using Turbo.Primitives.Achievements.Snapshots;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.StuffData;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// An achievement resolution furni (the New Year's Resolution and Lunar Challenge statues): its
/// owner picks an achievement on it and has until a date to reach its next level. In time, it
/// becomes a trophy engraved with the level's badge, their name and the date; too late, it
/// withers (<see cref="ResolutionStates"/>).
/// <para>
/// The resolution itself is its owner's, in <c>IPlayerResolutionGrain</c>: it goes on while the
/// furni is in an inventory or an empty room. The furni tells that grain what is asked of it and
/// shows what it is told back (<see cref="ShowResolutionInteraction"/>), so the room's turn never
/// waits on the query; it asks again when it is placed, when its room loads and when the time is
/// up.
/// </para>
/// </summary>
[RoomObjectLogic("achievement_resolution")]
public class FurnitureAchievementResolutionLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    protected override StuffDataType _stuffDataType => StuffDataType.StringKey;

    // The client asks with a packet of its own, and wired may not reach a level for anyone.
    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Nobody;

    public override bool CanChangeState() => false;

    public override bool CanWiredToggle() => false;

    public override async Task OnAttachAsync(CancellationToken ct)
    {
        await base.OnAttachAsync(ct);

        if (GetState() == ResolutionStates.IN_PROGRESS)
            Settle();
    }

    public override Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        TimerSystem.Cancel(_ctx.ObjectId);

        return base.OnPickupAsync(ctx, ct);
    }

    public override Task<bool> OnInteractAsync(
        ActionContext ctx,
        FurnitureInteraction interaction,
        CancellationToken ct
    ) =>
        interaction switch
        {
            OpenResolutionInteraction open => Task.FromResult(
                Ask(ctx, interaction, open.AchievementId == 0 ? "open" : "make", (grain, furni) =>
                    open.AchievementId == 0
                        ? grain.OpenAsync(furni, CancellationToken.None)
                        : grain.MakeAsync(furni, open.AchievementId, CancellationToken.None)
                )
            ),
            ResetResolutionInteraction => Task.FromResult(
                Ask(ctx, interaction, "reset", (grain, furni) =>
                    grain.ResetAsync(furni, CancellationToken.None)
                )
            ),
            ShowResolutionInteraction show => ShowAsync(ctx, show),
            _ => base.OnInteractAsync(ctx, interaction, ct),
        };

    /// <summary>Passes on what the furni's owner asks of it; nobody else may ask anything.</summary>
    private bool Ask(
        ActionContext ctx,
        FurnitureInteraction interaction,
        string what,
        Func<IPlayerResolutionGrain, ResolutionFurniSnapshot, Task> ask
    )
    {
        if (!IsOwnedOutrightBy(ctx))
            return Reject(ctx, interaction, "not the owner");

        // The client asks nothing of a trophy or a withered one: they stay what they became.
        if (GetState() is not (ResolutionStates.NOT_STARTED or ResolutionStates.IN_PROGRESS))
            return Reject(ctx, interaction, "its resolution is over");

        Tell(what, ask);

        return true;
    }

    private void Settle() =>
        Tell("settle", (grain, furni) => grain.SettleAsync(furni, CancellationToken.None));

    // Told, not awaited: the room must not wait on the query behind it.
    private void Tell(
        string what,
        Func<IPlayerResolutionGrain, ResolutionFurniSnapshot, Task> tell
    ) =>
        tell(GrainFactory.GetPlayerResolutionGrain(_ctx.RoomObject.OwnerId), Describe())
            .LogAndForget(
                Logger,
                "{What} the resolution of item {ItemId} in room {RoomId}",
                what,
                _ctx.ObjectId,
                _ctx.RoomId
            );

    private ResolutionFurniSnapshot Describe()
    {
        var data = FurnitureExtraDataSections.ReadDefinition<ResolutionData>(
            _ctx.Definition.ExtraData,
            ResolutionData.SECTION,
            Logger
        );

        return new()
        {
            RoomId = _ctx.RoomId,
            ItemId = _ctx.ObjectId,
            Achievements = data?.Achievements ?? [],
            EndsAtUtc = data?.EndsAt?.UtcDateTime,
        };
    }

    /// <summary>Shows what became of its resolution; only the hotel says.</summary>
    private async Task<bool> ShowAsync(ActionContext ctx, ShowResolutionInteraction show)
    {
        if (ctx.Origin != ActionOrigin.System)
            return Reject(ctx, show, "only the hotel says what a resolution furni shows");

        TimerSystem.Cancel(_ctx.ObjectId);

        if (show.EndsAtUtc is { } endsAt)
            TimerSystem.Schedule(_ctx.ObjectId, endsAt - UtcNow.UtcDateTime, _ =>
            {
                Settle();

                return Task.CompletedTask;
            });

        var values = ResolutionFurniData.Compose(
            show.State,
            show.BadgeCode,
            show.PlayerName,
            show.Date
        );

        // Asked about again and nothing changed: nothing to save or send.
        if (StuffData is IStringStuffData strings && strings.Data.SequenceEqual(values))
            return true;

        return await SetStringDataAsync(values);
    }
}
