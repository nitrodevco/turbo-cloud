using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// Shared by "Set Highlight" and "Set Visibility": how furni or users look, for the selected users
/// or for everyone. It is all drawn by the client; the room only tells the players who should see
/// it.
/// <para>
/// Sources (<c>mergedSelections</c> [[0,1],[-1,0]]): the target furni are furni slot 0, the
/// target users user slot 1, the audience user slot 0 (not used for "everyone"). The wire has
/// no audience: selected users get the same message, and nobody selected means no message. An
/// "everyone" effect goes to the whole room and is kept for players who enter later; a selected
/// users one is not (official client capture 2026-10-20).
/// </para>
/// </summary>
public abstract class FurnitureWiredAppearanceActionLogic<TAppearance>(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    private const int PARAM_EVERYONE = 0;

    private const int SLOT_TARGET_FURNI = 0;
    private const int USER_SLOT_AUDIENCE = 0;
    private const int USER_SLOT_TARGET = 1;

    // Habbo's editor lets both pick wall items (AllowWallFurni true, official client capture
    // 2026-12-14, docs/wired-effects.md), and the client draws a negative (wall item) id as a
    // wall item (RoomEngine getWiredFurniCategory).
    protected override bool AllowsWallFurni => true;

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() =>
        [WiredSources.Users, WiredSources.Users];

    /// <summary>The int that says the targets are users, not furni.</summary>
    protected abstract int TargetUsersParam { get; }

    /// <summary>The look the box was saved with.</summary>
    protected abstract TAppearance GetAppearance();

    /// <summary>Whether a furni takes this look; one that does not is left out.</summary>
    protected virtual bool AppliesTo(IRoomItem item, TAppearance appearance) => true;

    protected abstract IComposer ComposeForFurni(
        ImmutableArray<int> furniIds,
        TAppearance appearance
    );

    protected abstract IComposer ComposeForUsers(
        ImmutableArray<int> roomIndices,
        TAppearance appearance
    );

    /// <summary>Keeps the look for whoever walks in later.</summary>
    protected abstract void KeepForFurni(ImmutableArray<int> furniIds, TAppearance appearance);

    /// <inheritdoc cref="KeepForFurni"/>
    protected abstract void KeepForUsers(ImmutableArray<int> roomIndices, TAppearance appearance);

    public sealed override Task<bool> ExecuteAsync(
        IWiredExecutionContext ctx,
        CancellationToken ct
    ) => Task.FromResult(Show(ctx));

    private bool Show(IWiredExecutionContext ctx)
    {
        var appearance = GetAppearance();
        var targetUsers = GetIntParamOrDefault(TargetUsersParam, false);
        var targets = targetUsers ? GetTargetUsers(ctx) : GetTargetFurni(ctx, appearance);

        if (targets.IsEmpty)
            return false;

        var composer = targetUsers
            ? ComposeForUsers(targets, appearance)
            : ComposeForFurni(targets, appearance);

        if (GetIntParamOrDefault(PARAM_EVERYONE, false))
        {
            if (targetUsers)
                KeepForUsers(targets, appearance);
            else
                KeepForFurni(targets, appearance);

            _roomGrain.SendComposerToRoomAndForget(composer);

            return true;
        }

        var audience = GetPlayers(WiredSlotSelection.ForUserSlot(this, ctx, USER_SLOT_AUDIENCE));

        if (audience.Count == 0)
            return false;

        // Told, not awaited: this runs in the room tick, and a presence may be waiting on the
        // room.
        GrainFactory
            .SendComposerToPlayersAsync(
                audience.Select(x => x.PlayerId),
                composer,
                CancellationToken.None
            )
            .LogAndForget(
                Logger,
                "send what wired box {Logic} shows in room {RoomId}",
                GetType().Name,
                _roomGrain.RoomId
            );

        return true;
    }

    private ImmutableArray<int> GetTargetUsers(IWiredExecutionContext ctx) =>
        [
            .. GetAvatars(WiredSlotSelection.ForUserSlot(this, ctx, USER_SLOT_TARGET))
                .Select(x => (int)x.ObjectId),
        ];

    /// <summary>The target furni as wired names them to the client (a wall item by its id made negative).</summary>
    private ImmutableArray<int> GetTargetFurni(IWiredExecutionContext ctx, TAppearance appearance)
    {
        var ids = ImmutableArray.CreateBuilder<int>();

        foreach (
            var id in WiredSlotSelection.ForSlot(this, ctx, SLOT_TARGET_FURNI).SelectedFurniIds
        )
        {
            if (FurniModule.TryGetItem(id, out var item) && AppliesTo(item, appearance))
                ids.Add(WiredFurniIds.ToClient(item));
        }

        return ids.ToImmutable();
    }
}
