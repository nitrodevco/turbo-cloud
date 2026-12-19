using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Messages.Outgoing.Room.Pets;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Pets;
using Turbo.Primitives.Pets.Enums;
using Turbo.Primitives.Pets.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Quests;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Events.Pet;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Object.Logic.Furniture.Floor;

namespace Turbo.Rooms.Grains.Modules;

/// <summary>
/// Pets standing in the room: placement and pick-up against the owner's inventory, the info
/// stand, and the stats the room mutates while the pet is here. Behaviour over time runs in
/// <see cref="Systems.RoomPetTickSystem"/>.
/// </summary>
public sealed partial class RoomPetModule(RoomGrain roomGrain) : RoomGrainComponent(roomGrain)
{
    private readonly Dictionary<int, int> _lastPersistedTileByPetId = [];
    private readonly Random _random = new();

    public IReadOnlyList<IRoomPet> Pets => State.Pets;

    internal async Task EnsurePetsLoadedAsync(CancellationToken ct)
    {
        if (State.IsPetsLoaded)
            return;

        var pets = await _roomGrain._npcProvider.LoadPetsByRoomIdAsync(_roomGrain.RoomId, ct);

        foreach (var pet in pets)
        {
            if (!TryGetPet(pet.Id, out _))
                await StandLoadedAsync(
                    "Pet",
                    pet.Id,
                    pet.X,
                    pet.Y,
                    pet.Z,
                    (tileIdx, z) =>
                    {
                        var (tileX, tileY) = MapModule.GetTileXY(tileIdx);
                        var standing = pet with { X = tileX, Y = tileY, Z = z };

                        return AttachPetAsync(standing, tileIdx, standing.Rotation, ct);
                    },
                    ct
                );
        }

        State.IsPetsLoaded = true;
    }

    /// <summary>
    /// How a pet or a bot the room read from the database comes to stand in it: on the tile it was
    /// left on, or a free one when the floor plan no longer has that tile. One that cannot be is
    /// logged and left out, its row as it was, and the room loads without it; the next load tries
    /// it again. Both kinds load through here, and each skips those it already has: a load cut
    /// short (whoever was on the way in gave up) is taken up where it stopped.
    /// </summary>
    internal async Task StandLoadedAsync(
        string kind,
        int id,
        int x,
        int y,
        Altitude z,
        Func<int, Altitude, Task<bool>> attach,
        CancellationToken ct
    )
    {
        try
        {
            if (MapModule.InBounds(x, y))
                await attach(MapModule.ToIdx(x, y), z);
            else if (TryFindFreeTile(0, 0, out var tileIdx))
                await attach(tileIdx, MapModule.GetTileHeight(tileIdx));
            else
                Logger.LogWarning(
                    "{Kind} {Id} has no tile to stand on in room {RoomId}; leaving it unplaced",
                    kind,
                    id,
                    _roomGrain.RoomId
                );
        }
        catch (Exception ex)
            when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Logger.LogError(
                ex,
                "{Kind} {Id} failed to load and is left out of room {RoomId}",
                kind,
                id,
                _roomGrain.RoomId
            );
        }
    }

    public bool TryGetPet(int petId, [NotNullWhen(true)] out IRoomPet? pet)
    {
        pet = null;

        if (
            !State.AvatarsByPetId.TryGetValue(petId, out var objectId)
            || !AvatarModule.TryGetAvatar(objectId, out var avatar)
            || avatar is not IRoomPet roomPet
        )
            return false;

        pet = roomPet;

        return true;
    }

    private Task SendPlacingErrorAsync(
        ActionContext ctx,
        PetPlacingErrorType error,
        CancellationToken ct
    ) =>
        GrainFactory.SendComposerToPlayerAsync(
            ctx.PlayerId,
            new PetPlacingErrorMessageComposer { Error = error },
            ct
        );

    /// <summary>The pet's owner, or the room owner, may manage a placed pet.</summary>
    internal async Task<bool> CanManageAsync(ActionContext ctx, IRoomPet pet) =>
        pet.OwnerId == ctx.PlayerId || await SecurityModule.GetIsRoomOwnerAsync(ctx);

    public async Task<bool> PlacePetAsync(
        ActionContext ctx,
        int petId,
        int x,
        int y,
        CancellationToken ct
    )
    {
        if (!AvatarModule.TryGetPlayer(ctx.PlayerId, out _))
            return false;

        // Anyone may place a pet in a room that allows pets, and only the room owner in one that
        // does not. Bots are the owner's alone (RoomBotModule.PlaceBotAsync); the two differ on
        // purpose.
        var room = State.RoomSnapshot;

        if (!room.AllowPets && !await SecurityModule.GetIsRoomOwnerAsync(ctx))
        {
            await SendPlacingErrorAsync(ctx, PetPlacingErrorType.ForbiddenInFlat, ct);

            return false;
        }

        if (Pets.Count >= PetConfig.MaxPetsPerRoom)
        {
            await SendPlacingErrorAsync(ctx, PetPlacingErrorType.MaxPetsInRoom, ct);

            return false;
        }

        var placeCause = MovementCause.New(MovementCauses.PET_PLACE, ctx.PlayerId, petId);

        var placed = await PlaceFromInventoryAsync(
            ctx,
            "pet",
            petId,
            x,
            y,
            () =>
                _roomGrain
                    ._grainFactory.GetInventoryGrain(ctx.PlayerId)
                    .TryCheckOutPetAsync(petId, _roomGrain.RoomId, placeCause, ct),
            snapshot =>
                _roomGrain
                    ._grainFactory.GetInventoryGrain(ctx.PlayerId)
                    .ReturnPetAsync(snapshot, placeCause.ForRefund(), CancellationToken.None),
            (snapshot, tileIdx, z) =>
            {
                var (tileX, tileY) = MapModule.GetTileXY(tileIdx);
                var standing = snapshot with
                {
                    RoomId = _roomGrain.RoomId,
                    X = tileX,
                    Y = tileY,
                    Z = z,
                };

                return AttachPetAsync(standing, tileIdx, standing.Rotation, ct);
            },
            chosenTaken =>
                SendPlacingErrorAsync(
                    ctx,
                    chosenTaken
                        ? PetPlacingErrorType.SelectedTileNotFree
                        : PetPlacingErrorType.NoFreeTiles,
                    ct
                )
        );

        if (!placed)
            return false;

        if (TryGetPet(petId, out var pet))
        {
            Persist(pet);

            if (
                pet.OwnerId == ctx.PlayerId
                && !pet.IsMonsterplant
                && State.RoomSnapshot.OwnerId != ctx.PlayerId
            )
                GrainFactory.CountRewardTrackAction(
                    ctx.PlayerId,
                    RewardTrackActionTypes.PET_OTHER_USERS_ROOM,
                    Logger
                );
        }

        return true;
    }

    /// <summary>Only monsterplants are moved by hand; every other pet walks on its own.</summary>
    public async Task<bool> MovePetAsync(
        ActionContext ctx,
        int petId,
        int x,
        int y,
        Rotation rotation,
        CancellationToken ct
    )
    {
        if (!TryGetPet(petId, out var pet) || !pet.IsMonsterplant)
            return false;

        if (!await CanManageAsync(ctx, pet))
            return false;

        if (!MapModule.InBounds(x, y))
            return false;

        var tileIdx = MapModule.ToIdx(x, y);
        var currentIdx = MapModule.ToIdx(pet.X, pet.Y);

        if (tileIdx != currentIdx)
        {
            if (!IsTileFreeForNpc(tileIdx))
                return false;

            await AvatarModule.RelocateAvatarAsync(pet, tileIdx, ct);
        }

        if (rotation != Rotation.None)
            pet.SetRotation(rotation);

        pet.MarkDirty();

        Persist(pet);

        return true;
    }

    /// <summary>
    /// A pet back to its owner's inventory. Flash offers Pick up on someone else's pet to the
    /// room's owner, controller level 1 and up and staff controlling every room
    /// (<c>PetMenuView.as:101-104</c>, WIN63-202610201032), so rights take a guest's pet home too.
    /// </summary>
    public async Task<bool> PickupPetAsync(ActionContext ctx, int petId, CancellationToken ct)
    {
        if (!TryGetPet(petId, out var pet))
            return false;

        if (
            pet.OwnerId != ctx.PlayerId
            && await SecurityModule.GetControllerLevelAsync(ctx) < RoomControllerType.Rights
        )
            return false;

        var snapshot = pet.GetPetSnapshot();

        if (
            !await _roomGrain
                ._grainFactory.GetInventoryGrain(pet.OwnerId)
                .ReturnPetAsync(
                    snapshot,
                    MovementCause.New(MovementCauses.PET_PICKUP, ctx.PlayerId, pet.PetId),
                    ct
                )
        )
        {
            Logger.LogError(
                "Pet {PetId} picked up from room {RoomId} could not be returned to player {OwnerId}",
                petId,
                _roomGrain.RoomId,
                pet.OwnerId
            );
            return false;
        }

        await RemovePetAvatarAsync(ctx, pet, ct);
        return true;
    }

    /// <summary>
    /// Staff taking a pet out of the room from the admin panel: back to its owner's inventory, as
    /// the owner would pick it up.
    /// </summary>
    public async Task<bool> StaffPickupPetAsync(int petId, CancellationToken ct)
    {
        if (!TryGetPet(petId, out var pet))
            return false;

        var ctx = ActionContext.CreateForSystem(_roomGrain.RoomId);

        if (
            !await _roomGrain
                ._grainFactory.GetInventoryGrain(pet.OwnerId)
                .ReturnPetAsync(
                    pet.GetPetSnapshot(),
                    MovementCause.New(MovementCauses.PET_PICKUP, ctx.PlayerId, pet.PetId),
                    ct
                )
        )
        {
            Logger.LogError(
                "Pet {PetId} taken out of room {RoomId} by staff could not be returned to player {OwnerId}",
                petId,
                _roomGrain.RoomId,
                pet.OwnerId
            );
            return false;
        }

        await RemovePetAvatarAsync(ctx, pet, ct);
        return true;
    }

    /// <summary>
    /// Staff setting a pet from the admin panel: each value given, held to the hotel's lengths and
    /// limits, and the room and its owner told once. A new name re-sends the pet whole, as the
    /// Users packet is the only carrier of a name. A level sets the experience to where that
    /// level starts; a monsterplant's level is left alone, as it grows with time.
    /// </summary>
    public async Task<bool> StaffUpdatePetAsync(
        int petId,
        PetStaffEditSnapshot edit,
        CancellationToken ct
    )
    {
        if (!TryGetPet(petId, out var pet))
            return false;

        var name = edit.Name?.Trim();

        if (
            name is not null
            && (name.Length < PetConfig.NameMinLength || name.Length > PetConfig.NameMaxLength)
        )
            return false;

        if (edit.Energy is { } energy)
            pet.SetEnergy(Math.Clamp(energy, 0, PetConfig.MaxEnergy));

        if (edit.Nutrition is { } nutrition)
            pet.SetNutrition(Math.Clamp(nutrition, 0, PetConfig.MaxNutrition));

        if (edit.AnyoneCanRide is { } anyoneCanRide)
            pet.SetAnyoneCanRide(anyoneCanRide);

        var permissionChanged =
            edit.HasBreedingPermission is { } permission && permission != pet.HasBreedingPermission;

        if (permissionChanged)
            pet.SetBreedingPermission(edit.HasBreedingPermission!.Value);

        var level =
            edit.Level is { } wanted && !pet.IsMonsterplant
                ? Math.Clamp(wanted, 1, MaxLevelFor(pet))
                : pet.Level;

        if (level != pet.Level)
        {
            pet.SetLevel(level);
            pet.SetExperience(level > 1 ? ExperienceToLevel(level - 1) : 0);
            RefreshFlags(pet);
            RefreshPosture(pet);

            await _roomGrain.SendComposerToRoomAsync(
                new PetLevelUpdateMessageComposer
                {
                    ObjectId = pet.ObjectId,
                    PetId = pet.PetId,
                    Level = pet.Level,
                },
                ct
            );
            permissionChanged = true;
        }

        if (permissionChanged)
            await BroadcastStatusAsync(pet, ct);

        if (name is not null && name != pet.Name)
            await ShowUnderNameAsync(pet, name, ct);

        Persist(pet);
        await SendInfoToOwnerAsync(pet, ct);

        return true;
    }

    /// <summary>
    /// The owner renaming their pet standing here (the info stand's rename dialog, client build
    /// 116 on), under the rules a name given in this room is held to. The client hides the
    /// button for a dead monsterplant waiting to be revived, so that one is refused. The row is
    /// written before the answer: the client asks for its pets tab again on success, and that
    /// list reads a placed pet's row.
    /// </summary>
    public async Task<bool> RenamePetAsync(
        ActionContext ctx,
        int petId,
        string name,
        CancellationToken ct
    )
    {
        if (!TryGetPet(petId, out var pet) || pet.OwnerId != ctx.PlayerId)
            return false;

        RefreshFlags(pet);

        if (pet.IsMonsterplant && pet.CanRevive)
            return false;

        var status = PetNames.Validate(
            name,
            PetConfig.NameMinLength,
            PetConfig.NameMaxLength,
            WordFilter
        );

        if (status != PetNameValidationType.Ok)
            return false;

        var approved = name.Trim();

        if (approved != pet.Name)
            await ShowUnderNameAsync(pet, approved, ct);

        Persist(pet);
        await PersistNowAsync(ct);

        return true;
    }

    // The Users packet is the only carrier of a name, so the room sees the pet leave and arrive.
    private async Task ShowUnderNameAsync(IRoomPet pet, string name, CancellationToken ct)
    {
        pet.SetName(name);

        await _roomGrain.SendComposerToRoomAsync(
            new UserRemoveMessageComposer { ObjectId = pet.ObjectId },
            ct
        );
        await _roomGrain.SendComposerToRoomAsync(
            new UsersMessageComposer { Avatars = [pet.GetSnapshot()] },
            ct
        );
    }

    /// <summary>
    /// <c>:ejectpets</c>: every pet that is not the player's own goes back to its owner, as the
    /// player would pick each up. The Flash client sends the line only for the room's owner or a
    /// controller of every room (<c>SessionDataManager.ejectPets</c>), which is who may pick up
    /// another's pet. Null when the player is neither; otherwise how many left the room.
    /// </summary>
    public async Task<int?> EjectPetsAsync(ActionContext ctx, CancellationToken ct)
    {
        if (!await SecurityModule.GetIsRoomOwnerAsync(ctx))
            return null;

        var ejected = 0;

        foreach (var pet in Pets.Where(x => x.OwnerId != ctx.PlayerId).ToList())
        {
            if (await PickupPetAsync(ctx, pet.PetId, ct))
                ejected++;
        }

        return ejected;
    }

    private async Task<bool> AttachPetAsync(
        PetSnapshot snapshot,
        int tileIdx,
        Rotation rotation,
        CancellationToken ct
    )
    {
        var objectId = AvatarModule.GetNextObjectId();
        var pet = _roomGrain._avatarProvider.CreateAvatarFromPetSnapshot(objectId, snapshot);

        pet.NextTileId = tileIdx;

        RefreshFlags(pet);
        RefreshPosture(pet);

        if (!await ObjectModule.AttatchObjectAsync(pet, ct))
            return false;

        pet.SetRotation(rotation == Rotation.None ? Rotation.South : rotation);

        State.AvatarsByPetId[pet.PetId] = pet.ObjectId;
        _lastPersistedTileByPetId[pet.PetId] = tileIdx;

        return true;
    }

    internal async Task RemovePetAvatarAsync(ActionContext ctx, IRoomPet pet, CancellationToken ct)
    {
        if (pet.IsRiding)
            await DismountAsync(pet, ct);

        await LeaveNestAsync(pet, ct);
        await CancelPlantBreedingsInvolvingAsync(pet.PetId, ct);

        await ObjectModule.RemoveObjectAsync(ctx, pet, ct);

        State.AvatarsByPetId.Remove(pet.PetId);
        _lastPersistedTileByPetId.Remove(pet.PetId);

        // Whatever is kept by avatar lets go of the pet on this, as it does of a player or a
        // bot: the wired user variables a pet held used to stay for the room's life.
        await _roomGrain.PublishRoomEventAsync(
            new PetRemovedEvent
            {
                RoomId = _roomGrain.RoomId,
                CausedBy = ctx,
                ObjectId = pet.ObjectId,
            },
            ct
        );
    }

    /// <summary>
    /// Returns every pet to its owner's inventory, as a room deletion requires. Same shape as
    /// <see cref="RoomBotModule.ReturnAllToOwnersAsync"/>: a pet the inventory refuses, or whose
    /// return throws, is logged and left to the deletion's backstop, so one bad pet cannot leave
    /// the room half deleted.
    /// </summary>
    internal async Task ReturnAllToOwnersAsync(CancellationToken ct)
    {
        var pets = Pets.ToList();

        await Task.WhenAll(
            pets.GroupBy(x => x.OwnerId).Select(owned => ReturnToOwnerAsync(owned.Key, owned, ct))
        );
        foreach (var pet in pets)
            await RemovePetAvatarAsync(ActionContext.CreateForSystem(_roomGrain.RoomId), pet, ct);
    }

    private async Task ReturnToOwnerAsync(
        PlayerId ownerId,
        IEnumerable<IRoomPet> pets,
        CancellationToken ct
    )
    {
        var inventory = GrainFactory.GetInventoryGrain(ownerId);

        foreach (var pet in pets)
        {
            var cause = MovementCause.New(MovementCauses.ROOM_DELETE, 0, _roomGrain.RoomId.Value);

            // A return that throws (the inventory's write failed, the call timed out) is a
            // refusal too: the backstop sends the row home. Only cancellation stops the deletion.
            Exception? failure = null;

            try
            {
                if (await inventory.ReturnPetAsync(pet.GetPetSnapshot(), cause, ct))
                    continue;
            }
            catch (Exception ex)
                when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                failure = ex;
            }

            Logger.LogError(
                failure,
                "Pet {PetId} could not be returned to player {OwnerId} while room {RoomId} is deleted",
                pet.PetId,
                ownerId,
                _roomGrain.RoomId
            );
        }
    }

    /// <summary>
    /// How a pet or a bot leaves its owner's inventory and stands in the room: pick a tile, take
    /// the row out of the inventory, check the tile is still free (the inventory is another
    /// grain, so the room may have changed meanwhile), stand it there, and hand the row back if
    /// any of that fails. Both kinds place through here; what differs is passed in. Who may
    /// place, and the room's cap, are each kind's own rule and checked before this.
    /// </summary>
    /// <param name="giveBack">
    /// Puts the row back in the inventory, whoever has given up by then: it has left it already.
    /// </param>
    /// <param name="refuseTile">
    /// Tells the player no tile was found: true when the tile they chose is taken, false when
    /// the room has no free tile at all. A bot's error table has only the first, so a bot
    /// answers both with it.
    /// </param>
    internal async Task<bool> PlaceFromInventoryAsync<TSnapshot>(
        ActionContext ctx,
        string kind,
        int id,
        int x,
        int y,
        Func<Task<TSnapshot?>> checkOut,
        Func<TSnapshot, Task<bool>> giveBack,
        Func<TSnapshot, int, Altitude, Task<bool>> attach,
        Func<bool, Task> refuseTile
    )
        where TSnapshot : class
    {
        // The inventory's place button sends (0, 0) when no tile was chosen.
        var chosen = x != 0 || y != 0;

        if (!TryFindFreeTile(x, y, out var tileIdx, chosen))
        {
            await refuseTile(chosen);

            return false;
        }

        var snapshot = await checkOut();

        if (snapshot is null)
        {
            Logger.LogWarning(
                "Player {PlayerId} tried to place {Kind} {Id} they do not hold in room {RoomId}",
                ctx.PlayerId,
                kind,
                id,
                _roomGrain.RoomId
            );

            return false;
        }

        // The tile may have been taken while the inventory was consulted: a chosen tile is then
        // refused as it would have been before, and only a tile the room picked is picked again.
        if (!IsTileFreeForNpc(tileIdx) && (chosen || !TryFindFreeTile(0, 0, out tileIdx)))
        {
            await GiveBackAsync(snapshot);
            await refuseTile(chosen);

            return false;
        }

        var attached = false;

        try
        {
            attached = await attach(snapshot, tileIdx, MapModule.GetTileHeight(tileIdx));
        }
        finally
        {
            if (!attached)
                await GiveBackAsync(snapshot);
        }

        return attached;

        async Task GiveBackAsync(TSnapshot taken)
        {
            if (!await giveBack(taken))
                Logger.LogError(
                    "{Kind} {Id} could not be placed in room {RoomId} nor returned to player {PlayerId}",
                    kind,
                    id,
                    _roomGrain.RoomId,
                    ctx.PlayerId
                );
        }
    }

    /// <summary>
    /// A tile a pet or bot can stand on. With <paramref name="exact"/> only the given tile is
    /// considered; otherwise the search spirals out from it (the door when nothing was chosen).
    /// </summary>
    internal bool TryFindFreeTile(int x, int y, out int tileIdx, bool exact = false)
    {
        tileIdx = -1;

        var map = MapModule;

        if (exact)
        {
            if (!map.InBounds(x, y) || !IsTileFreeForNpc(map.ToIdx(x, y)))
                return false;

            tileIdx = map.ToIdx(x, y);

            return true;
        }

        var model = State.Model;
        var startX = map.EntryX;
        var startY = map.EntryY;
        var maxRadius = Math.Max(map.Width, map.Height);

        for (var radius = 0; radius <= maxRadius; radius++)
        {
            for (var dx = -radius; dx <= radius; dx++)
            {
                for (var dy = -radius; dy <= radius; dy++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != radius)
                        continue;

                    var candidateX = startX + dx;
                    var candidateY = startY + dy;

                    if (!map.InBounds(candidateX, candidateY))
                        continue;

                    var idx = map.ToIdx(candidateX, candidateY);

                    // The door tile itself is left free for arriving players.
                    if (radius == 0 && model is not null)
                        continue;

                    if (!IsTileFreeForNpc(idx))
                        continue;

                    tileIdx = idx;

                    return true;
                }
            }
        }

        return false;
    }

    internal bool IsTileFreeForNpc(int tileIdx)
    {
        if (!MapModule.InBounds(tileIdx))
            return false;

        var flags = State.TileFlags[tileIdx];

        if (flags.Has(RoomTileFlags.Disabled) || flags.Has(RoomTileFlags.Closed))
            return false;

        if (flags.Has(RoomTileFlags.AvatarOccupied))
            return false;

        return !flags.Has(RoomTileFlags.FurnitureOccupied) || flags.Has(RoomTileFlags.Walkable);
    }

    /// <summary>Whether the pet may sit or lie down: a saddled one stays on its feet.</summary>
    internal bool CanRest(IRoomPet pet) => PetConfig.SaddledPetsRest || !pet.HasSaddle;

    /// <summary>
    /// Whether a Pet Movement Disabler in the room is switched on: pets then take no walk of their
    /// own (<see cref="FurniturePetMovementDisableLogic"/>).
    /// </summary>
    internal bool IsMovementDisabled =>
        FurniModule.LogicsOf<FurniturePetMovementDisableLogic>().Any(x => x.IsOn);

    /// <summary>
    /// Stops every free pet walking where it chose to go, on the tile it is stepping onto. A pet
    /// its owner sent somewhere, or that is ridden, goes on.
    /// </summary>
    internal async Task StopOwnWalksAsync(CancellationToken ct)
    {
        // Finishing a step can set off what stands on the tile, which may take a pet away.
        foreach (var pet in Pets.ToList())
        {
            if (pet.IsWalking && pet.IsFreeRoaming && !pet.IsRiding)
                await AvatarModule.StopWalkingAsync(pet, ct);
        }
    }

    /// <summary>
    /// A tile a free pet may wander to: any tile an NPC may stand on, and a free seat for a pet
    /// that may sit. Official free pets walk onto sofas and sit there (official client capture
    /// 2026-10-18, 10 of 10 seat visits); a bot or a placed pet still keeps off seats.
    /// </summary>
    internal bool IsTileFreeForPetWalk(IRoomPet pet, int tileIdx)
    {
        if (IsTileFreeForNpc(tileIdx))
            return true;

        if (!CanRest(pet))
            return false;

        var flags = State.TileFlags[tileIdx];

        return flags.Has(RoomTileFlags.Sittable)
            && !flags.Has(RoomTileFlags.Disabled)
            && !flags.Has(RoomTileFlags.Closed)
            && !flags.Has(RoomTileFlags.AvatarOccupied);
    }

    /// <summary>The seat the pet stands on, if the furni on top of its tile is one.</summary>
    internal bool TryGetSeat(IRoomPet pet, [NotNullWhen(true)] out IRoomFloorItem? seat)
    {
        if (
            MapModule.TryGetHighestFloorItem(MapModule.ToIdx(pet.X, pet.Y), out seat)
            && seat.Logic.CanSit()
        )
            return true;

        seat = null;

        return false;
    }

    /// <summary>
    /// Ends a rest for a pet's next posture: off a seat it stands up, on a seat it stays seated
    /// at the pet's seat height (official: "sit 0.45 0" kept under every posture on a sofa).
    /// </summary>
    internal void StandOrStaySeated(IRoomPet pet)
    {
        pet.Lay(false);

        if (!TryGetSeat(pet, out _) || !CanRest(pet))
        {
            pet.Sit(false);

            return;
        }

        if (!pet.HasStatus(AvatarStatusType.Sit))
            SitDown(pet);
    }

    /// <summary>
    /// Sits the pet down where it stands. On a seat or bed it sits as a player does there, facing
    /// the way the furni faces and held there, at <see cref="TryGetRestingFurni"/>'s height; on
    /// the floor it sits the way it faces.
    /// </summary>
    internal void SitDown(IRoomPet pet)
    {
        if (TryGetRestingFurni(pet, out var furni, out var height))
            pet.Sit(true, height, furni.Rotation, canStandUp: false);
        else
            pet.Sit(true);
    }

    /// <summary>
    /// Lies the pet down where it stands, on a seat or bed facing its way as <see cref="SitDown"/>
    /// does.
    /// </summary>
    internal void LieDown(IRoomPet pet)
    {
        if (TryGetRestingFurni(pet, out var furni, out var height))
            pet.Lay(true, height, furni.Rotation);
        else
            pet.Lay(true);
    }

    /// <summary>
    /// The seat or bed on top of the pet's tile, and the height a pet rests at on it: the pet's
    /// seat height on a seat, which is lower than a player's, and the bed's own on a bed, as a pet
    /// walking onto one lies there. Every sit and lie of a pet asks this, so each faces the furni
    /// as a player does: a pet that sat facing its seat and then lay down or was told to sit kept
    /// whatever way it faced instead.
    /// </summary>
    private bool TryGetRestingFurni(
        IRoomPet pet,
        [NotNullWhen(true)] out IRoomFloorItem? furni,
        out Altitude height
    )
    {
        height = Altitude.Zero;

        if (!MapModule.TryGetHighestFloorItem(MapModule.ToIdx(pet.X, pet.Y), out furni))
            return false;

        if (furni.Logic.CanSit())
        {
            height = PetConfig.PetSeatHeight;

            return true;
        }

        if (furni.Logic.CanLay())
        {
            height = furni.Logic.GetPostureOffset();

            return true;
        }

        furni = null;

        return false;
    }

    /// <summary>The context-menu flags the client keys its buttons on.</summary>
    internal void RefreshFlags(IRoomPet pet)
    {
        if (!pet.IsMonsterplant)
        {
            pet.SetFlags(
                canBreed: PetTypes.CanNestBreed(pet.TypeId)
                    && pet.Level >= PetConfig.NestBreedingMinLevel,
                canHarvest: false,
                canRevive: false
            );

            return;
        }

        var grown = pet.Level >= PetConfig.MonsterplantMaxLevel;
        var dead = RemainingWellBeingSeconds(pet) <= 0;
        var harvestable =
            grown
            && !dead
            && (
                pet.HarvestedAtUtc is null
                || (UtcNow.UtcDateTime - pet.HarvestedAtUtc.Value).TotalSeconds
                    >= PetConfig.MonsterplantHarvestIntervalSeconds
            );

        // A plant breeds once ("Plants can be bred only once!", breedpets.widget.info) until a
        // re-breeding potion, which the client offers for a grown, living plant that cannot breed.
        pet.SetFlags(
            canBreed: grown && !dead && !pet.HasBred,
            canHarvest: harvestable,
            canRevive: dead
        );
    }

    internal void RefreshPosture(IRoomPet pet)
    {
        if (pet.IsMonsterplant)
            pet.SetPosture(PetPostures.ForMonsterplant(pet.Level));
    }

    /// <summary>
    /// Marks the pet's row out of date. The room snapshots it and hands it to persistence on its
    /// next hand-over, so a pet changed many times in between is written once, as it is then.
    /// </summary>
    internal void Persist(IRoomPet pet)
    {
        _lastPersistedTileByPetId[pet.PetId] = MapModule.ToIdx(pet.X, pet.Y);
        State.DirtyPetIds.Add(pet.PetId);
    }

    /// <summary>
    /// Writes the marked pets now rather than on the next hand-over, before something is granted
    /// for what they just gave up (a saddle taken off, a seed harvested): left for the hand-over,
    /// a crash in between kept the grant and gave it again.
    /// </summary>
    internal Task PersistNowAsync(CancellationToken ct) =>
        _roomGrain
            ._grainFactory.GetRoomPersistenceGrain(_roomGrain.RoomId)
            .WriteUseAsync(_roomGrain.RoomId, null, TakeDirtySnapshots(), ct);

    /// <summary>
    /// The rows of the pets marked since the last hand-over, as they stand now. A pet that left
    /// meanwhile is skipped: whoever took it wrote it back. A pet that has come to rest
    /// somewhere new since its position was last written is marked first.
    /// </summary>
    internal List<PetSnapshot> TakeDirtySnapshots()
    {
        foreach (var pet in Pets)
        {
            if (pet.IsWalking || pet.IsRiding)
                continue;

            var tileIdx = MapModule.ToIdx(pet.X, pet.Y);

            if (!_lastPersistedTileByPetId.TryGetValue(pet.PetId, out var last) || last != tileIdx)
                Persist(pet);
        }

        var dirtyIds = State.DirtyPetIds;
        var snapshots = new List<PetSnapshot>(dirtyIds.Count);

        foreach (var petId in dirtyIds)
        {
            if (TryGetPet(petId, out var pet))
                snapshots.Add(pet.GetPetSnapshot());
        }

        dirtyIds.Clear();

        return snapshots;
    }

    /// <summary>Whether any pet is still on its way somewhere, which keeps the room awake.</summary>
    internal bool AnyWalking()
    {
        foreach (var pet in Pets)
        {
            if (pet.IsWalking)
                return true;
        }

        return false;
    }

    public Task<bool> SelectPetAsync(ActionContext ctx, int petId, CancellationToken ct)
    {
        if (!TryGetPet(petId, out _))
            return Task.FromResult(false);

        AvatarModule.TouchAvatar(ctx.PlayerId, NowMs());

        return Task.FromResult(true);
    }

    public async Task<bool> RequestPetInfoAsync(ActionContext ctx, int petId, CancellationToken ct)
    {
        if (!TryGetPet(petId, out var pet))
            return false;

        RefreshFlags(pet);

        await GrainFactory.SendComposerToPlayerAsync(
            ctx.PlayerId,
            new PetInfoMessageComposer { Info = BuildInfo(pet) },
            ct
        );

        return true;
    }

    internal Task SendInfoToOwnerAsync(IRoomPet pet, CancellationToken ct) =>
        GrainFactory.SendComposerToPlayerAsync(
            pet.OwnerId,
            new PetInfoMessageComposer { Info = BuildInfo(pet) },
            ct
        );

    internal Task BroadcastStatusAsync(IRoomPet pet, CancellationToken ct) =>
        _roomGrain.SendComposerToRoomAsync(
            new PetStatusUpdateMessageComposer
            {
                ObjectId = pet.ObjectId,
                PetId = pet.PetId,
                CanBreed = pet.CanBreed,
                CanHarvest = pet.CanHarvest,
                CanRevive = pet.CanRevive,
                HasBreedingPermission = pet.HasBreedingPermission,
            },
            ct
        );

    internal PetInfoSnapshot BuildInfo(IRoomPet pet) =>
        new()
        {
            PetId = pet.PetId,
            Name = pet.Name,
            Level = pet.Level,
            MaxLevel = MaxLevelFor(pet),
            Experience = pet.Experience,
            ExperienceRequiredToLevel = ExperienceToLevel(pet.Level),
            Energy = pet.Energy,
            MaxEnergy = PetConfig.MaxEnergy,
            Nutrition = pet.Nutrition,
            MaxNutrition = PetConfig.MaxNutrition,
            Respect = pet.Respect,
            OwnerId = pet.OwnerId,
            AgeDays = Math.Max(0, (int)(UtcNow.UtcDateTime - pet.CreatedAtUtc).TotalDays),
            OwnerName = pet.OwnerName,
            BreedId = pet.PetFigure.BreedId,
            HasFreeSaddle = pet.HasSaddle,
            IsRiding = pet.IsRiding,
            SkillThresholds = [.. PetConfig.SkillThresholdLevels.OrderBy(x => x)],
            AccessRights = pet.AnyoneCanRide ? PetRiding.ACCESS_ANYONE : PetRiding.ACCESS_OWNER,
            CanBreed = pet.CanBreed,
            CanHarvest = pet.CanHarvest,
            CanRevive = pet.CanRevive,
            RarityLevel = pet.RarityLevel,
            MaxWellBeingSeconds = pet.IsMonsterplant ? MaxWellBeingSeconds(pet) : 0,
            RemainingWellBeingSeconds = pet.IsMonsterplant ? RemainingWellBeingSeconds(pet) : 0,
            RemainingGrowingSeconds = pet.IsMonsterplant ? RemainingGrowingSeconds(pet) : 0,
            HasBreedingPermission = pet.HasBreedingPermission,
        };

    internal int MaxLevelFor(IRoomPet pet) =>
        pet.IsMonsterplant ? PetConfig.MonsterplantMaxLevel : PetConfig.MaxLevel;

    /// <summary>Experience needed to leave <paramref name="level"/>; the top level never fills.</summary>
    internal int ExperienceToLevel(int level)
    {
        var thresholds = PetConfig.LevelExperienceThresholds;

        if (thresholds.Length == 0)
            return int.MaxValue;

        var index = Math.Clamp(level - 1, 0, thresholds.Length - 1);

        return thresholds[index];
    }

    /// <summary>The wellbeing a watered monsterplant has: less while it is still growing.</summary>
    internal int MaxWellBeingSeconds(IRoomPet pet) =>
        pet.Level >= PetConfig.MonsterplantMaxLevel
            ? PetConfig.MonsterplantWellBeingSeconds
            : PetConfig.MonsterplantBabyWellBeingSeconds;

    internal int RemainingWellBeingSeconds(IRoomPet pet)
    {
        var elapsed = (UtcNow.UtcDateTime - pet.WateredAtUtc).TotalSeconds;

        return (int)Math.Max(0, MaxWellBeingSeconds(pet) - elapsed);
    }

    /// <summary>
    /// Seconds until the monsterplant is fully grown, as the pet info and
    /// <c>~plant.remaining_growing_seconds</c> count it: from two days down to 0.
    /// </summary>
    internal int RemainingGrowingSeconds(IRoomPet pet) =>
        pet.Level >= PetConfig.MonsterplantMaxLevel
            ? 0
            : SecondsUntilLevel(pet, PetConfig.MonsterplantMaxLevel - 1);

    /// <summary>Seconds until the monsterplant grows its next level.</summary>
    internal int SecondsToNextLevel(IRoomPet pet) =>
        pet.Level >= PetConfig.MonsterplantMaxLevel ? 0 : SecondsUntilLevel(pet, pet.Level);

    private int SecondsUntilLevel(IRoomPet pet, int levelUps)
    {
        var at = pet.CreatedAtUtc.AddSeconds(
            (double)levelUps * PetConfig.MonsterplantGrowthSeconds
        );

        return (int)Math.Max(0, (at - UtcNow.UtcDateTime).TotalSeconds);
    }

    internal int NextRandom(int minInclusive, int maxExclusive) =>
        _random.Next(minInclusive, Math.Max(minInclusive + 1, maxExclusive));

    internal bool Chance(int percent) => _random.Next(100) < percent;
}
