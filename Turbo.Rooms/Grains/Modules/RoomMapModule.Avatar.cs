using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Logging;
using Turbo.Primitives;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Pets;

namespace Turbo.Rooms.Grains.Modules;

public sealed partial class RoomMapModule
{
    public async Task InvokeAvatarAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        try
        {
            avatar.NeedsInvoke = false;

            if (avatar.IsWalking)
                return;

            var posture = RoomAvatarModule.PostureOf(avatar);
            var canSit = false;
            var canLay = false;
            var inNest = false;

            if (TryGetHighestFloorItem(ToIdx(avatar.X, avatar.Y), out var floorItem))
            {
                // A rider stays in the saddle: Flash offers a rider no sit or stand at all
                // (OwnAvatarMenuView.as:181-185), so a seat or bed under the horse holds no one.
                var isRiding = PetModule.IsRiding(avatar);

                canSit = !isRiding && floorItem.Logic.CanSit();
                canLay = !isRiding && floorItem.Logic.CanLay();
                // A pet lies in its breeding nest until it leaves, also when the other parent
                // steps in beside it.
                inNest =
                    floorItem.Logic is FurniturePetBreedingNestLogic nest && nest.Holds(avatar);

                // A pet sits lower than a player on the same seat, and a saddled one not at all.
                var pet = avatar as IRoomPet;

                if (pet is not null)
                    canSit = canSit && PetModule.CanRest(pet);

                if (canSit && pet is not null)
                {
                    // One lying down on the seat (an idle "lay") stays lying there. Either way it
                    // faces the seat's way again, as a player does when the seat turns under them.
                    if (pet.HasStatus(AvatarStatusType.Lay))
                    {
                        canLay = true;
                        PetModule.LieDown(pet);
                    }
                    else
                        PetModule.SitDown(pet);
                }
                else if (canSit)
                    avatar.Sit(
                        true,
                        floorItem.Logic.GetPostureOffset(),
                        floorItem.Rotation,
                        canStandUp: false
                    );
                else if (canLay)
                    avatar.Lay(true, floorItem.Logic.GetPostureOffset(), floorItem.Rotation);

                await floorItem.Logic.OnInvokeAsync((IRoomAvatarContext)avatar.Logic.Context, ct);
            }

            if (!canSit && avatar.HasStatus(AvatarStatusType.Sit))
                avatar.Sit(false);

            if (!canLay && !inNest && avatar.HasStatus(AvatarStatusType.Lay))
                avatar.Lay(false);

            AvatarModule.PublishPostureChanged(avatar, posture);
            UpdateHeightForAvatar(avatar);
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Failed to update the tile state of avatar {ObjectId} in room {RoomId}",
                avatar.ObjectId,
                _roomGrain.RoomId
            );
        }
    }

    /// <param name="ignoreAvatars">
    /// Whether avatars already on the tile are no obstacle: what a teleport asks, since it puts an
    /// avatar down at once and several can share a tile. Closed and disabled tiles, and furni that
    /// cannot be stood on, still refuse.
    /// </param>
    public bool CanAvatarWalk(
        IRoomAvatar avatar,
        int tileIdx,
        bool isGoal = true,
        bool isDiagonalCheck = false,
        bool ignoreAvatars = false
    )
    {
        if (!InBounds(tileIdx))
            return false;

        var tileFlags = State.TileFlags[tileIdx];

        if (tileFlags.Has(RoomTileFlags.Disabled) || tileFlags.Has(RoomTileFlags.Closed))
            return false;

        // A furni that turns this avatar away is open to its walk's plan, which meets the
        // refusal at the step onto it; cutting past its corner is passing it all the same.
        if (isDiagonalCheck && PassageRefusing(avatar, tileIdx) is not null)
            return false;

        if (!ignoreAvatars && tileFlags.Has(RoomTileFlags.AvatarOccupied))
        {
            if (State.TileAvatarStacks[tileIdx].Contains(avatar.ObjectId))
                return true;

            if (
                (isGoal || State.RoomSnapshot.AllowBlocking)
                && !PetModule.CanJoinNestOn(avatar, tileIdx)
            )
                return false;
        }

        if (tileFlags.Has(RoomTileFlags.FurnitureOccupied))
        {
            if (
                (tileFlags.Has(RoomTileFlags.Sittable) || tileFlags.Has(RoomTileFlags.Layable))
                && (isDiagonalCheck || !isGoal)
            )
                return false;

            if (
                (tileFlags.Has(RoomTileFlags.Sittable) || tileFlags.Has(RoomTileFlags.Layable))
                && !isDiagonalCheck
                && isGoal
            )
                return true;

            if (!tileFlags.Has(RoomTileFlags.Walkable))
                return false;
        }

        return true;
    }

    /// <summary>
    /// The furni on a tile that turns this avatar away (<see cref="IRoomPassageLogic"/>: the HC
    /// gate or a group gate, to anyone but a member), or null. Its tile is open to every walk's plan: the step
    /// onto it is refused by the avatar tick, and a diagonal step past its corner counts it as a
    /// blocked side.
    /// </summary>
    public IRoomPassageLogic? PassageRefusing(IRoomAvatar avatar, int tileIdx) =>
        TryGetHighestFloorItem(tileIdx, out var item)
        && item.Logic is IRoomPassageLogic passage
        && !passage.Admits(avatar)
            ? passage
            : null;

    public bool CanAvatarWalkBetween(
        IRoomAvatar avatar,
        int pTileIdx,
        int nTileIdx,
        bool isGoal = true
    )
    {
        if (!CanAvatarWalk(avatar, nTileIdx, isGoal))
            return false;

        // The search asks this too, so a way is planned around a step too high to take rather
        // than over it and then refused on the first tick.
        if (
            Math.Abs(GetTileHeightForAvatar(nTileIdx) - GetTileHeightForAvatar(pTileIdx))
            > Math.Abs(RoomConfig.MaxStepHeight)
        )
            return false;

        var (fromX, fromY) = GetTileXY(pTileIdx);
        var (toX, toY) = GetTileXY(nTileIdx);

        if (RoomConfig.EnableDiagonalChecking && IsDiagonal(pTileIdx, nTileIdx))
        {
            var left = CanAvatarWalk(avatar, ToIdx(toX, fromY), true, true);
            var right = CanAvatarWalk(avatar, ToIdx(fromX, toY), true, true);

            if (!left && !right)
                return false;
        }

        return true;
    }

    public bool RollAvatar(IRoomAvatar avatar, int tileIdx, Altitude z)
    {
        if (!InBounds(tileIdx))
            throw new TurboException(TurboErrorCodeEnum.TileOutOfBounds);

        RemoveAvatar(avatar, false);

        avatar.SetPosition(GetX(tileIdx), GetY(tileIdx));

        AddAvatar(avatar, false);

        avatar.SetPositionZ(z);

        return true;
    }

    public void AddAvatar(IRoomAvatar avatar, bool flush)
    {
        var tileIdx = ToIdx(avatar.X, avatar.Y);

        AddAvatarAtIdx(avatar, tileIdx, flush);
    }

    public void AddAvatarAtIdx(IRoomAvatar avatar, int tileIdx, bool flush)
    {
        if (!InBounds(tileIdx))
            throw new TurboException(TurboErrorCodeEnum.TileOutOfBounds);

        State.TileAvatarStacks[tileIdx].Add(avatar.ObjectId);

        ComputeTile(tileIdx);

        if (flush) { }
    }

    public void RemoveAvatar(IRoomAvatar avatar, bool flush)
    {
        var tileIdx = ToIdx(avatar.X, avatar.Y);

        RemoveAvatarAtIdx(avatar, tileIdx, flush);
    }

    public void RemoveAvatarAtIdx(IRoomAvatar avatar, int tileIdx, bool flush)
    {
        if (!InBounds(tileIdx))
            throw new TurboException(TurboErrorCodeEnum.TileOutOfBounds);

        State.TileAvatarStacks[tileIdx].Remove(avatar.ObjectId);

        ComputeTile(tileIdx);

        if (flush) { }
    }

    public void UpdateHeightForAvatar(IRoomAvatar avatar)
    {
        var tileIdx = ToIdx(avatar.X, avatar.Y);

        if (!InBounds(tileIdx))
        {
            Logger.LogWarning(
                "Avatar {ObjectId} stands off the map of room {RoomId}; its height is left as it was",
                avatar.ObjectId,
                _roomGrain.RoomId
            );

            return;
        }

        var postureOffset = GetPostureOffset(tileIdx);

        avatar.PostureOffset = postureOffset;
        avatar.SetPositionZ(
            State.TileHeights[tileIdx] - postureOffset + PetModule.GetRiderLift(avatar)
        );
    }

    /// <summary>The height an avatar on this tile is drawn at; zero off the map.</summary>
    public Altitude GetTileHeightForAvatar(int tileIdx) =>
        InBounds(tileIdx) ? State.TileHeights[tileIdx] - GetPostureOffset(tileIdx) : Altitude.Zero;

    /// <summary>
    /// How far the furni on top of a tile lowers an avatar standing there (a seat, a bed); zero
    /// with nothing there. The one lookup, so the height an avatar is given and the height a
    /// step is judged by cannot disagree.
    /// </summary>
    private Altitude GetPostureOffset(int tileIdx) =>
        TryGetHighestFloorItem(tileIdx, out var item)
            ? item.Logic.GetPostureOffset()
            : Altitude.Zero;
}
