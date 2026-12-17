using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// Shared by the camera effects (habbo-js 140): the first user slot is who sees it ("Affected
/// users:"). A box with a subject too, what the camera goes to or who speaks, reads it from a
/// furni slot or a user slot, whichever its "is a user" param says.
/// </summary>
public abstract class FurnitureWiredCinematicActionLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    protected const int SLOT_VIEWERS = 0;
    protected const int SLOT_SUBJECT_FURNI = 0;
    protected const int SLOT_SUBJECT_USERS = 1;

    protected const int MAX_DURATION_MS = 60_000;
    protected const int MAX_ZOOM_DURATION_MS = 20_000;
    protected const int DEFAULT_ZOOM_DURATION_MS = 800;
    protected const int MIN_ZOOM = 50;
    protected const int MAX_ZOOM = 1600;
    protected const int DEFAULT_ZOOM = 200;

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    protected List<IRoomPlayer> GetViewers(IWiredContext ctx) =>
        GetPlayers(WiredSlotSelection.ForUserSlot(this, ctx, SLOT_VIEWERS));

    /// <summary>Plays the box's operation for every viewer; false when nobody got it.</summary>
    protected async Task<bool> PlayForViewersAsync(
        IWiredContext ctx,
        ImmutableArray<int> operation,
        bool needsControl,
        CancellationToken ct
    )
    {
        var played = false;

        foreach (var viewer in GetViewers(ctx))
            played |= await CinematicSystem.PlayAsync(
                viewer,
                (WiredActionType)WiredCode,
                operation,
                needsControl,
                ct
            );

        return played;
    }

    /// <summary>The furni of one slot, or the users, bots and pets of the other.</summary>
    protected List<IRoomObject> GetSubjects(
        IWiredContext ctx,
        bool areUsers,
        int furniSlot = SLOT_SUBJECT_FURNI,
        int userSlot = SLOT_SUBJECT_USERS
    )
    {
        if (areUsers)
            return [.. GetAvatars(WiredSlotSelection.ForUserSlot(this, ctx, userSlot))];

        var furni = WiredSlotSelection.ForSlot(this, ctx, furniSlot);

        return [.. GetFloorItems(furni), .. GetWallItems(furni)];
    }
}
