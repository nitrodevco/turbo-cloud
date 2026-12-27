using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Grains;
using Turbo.Rooms.Object.Logic.Furniture.Floor;

namespace Turbo.Rooms.Wired;

public sealed class WiredExecutionContext(RoomGrain roomGrain)
    : WiredContext(roomGrain),
        IWiredExecutionContext
{
    public DateTimeOffset RoomLocalTime => WiredSystem.GetRoomLocalTime();

    /// <summary>Where "Change Variable Value" holds its change back; null when it changes at once.</summary>
    internal WiredVariableChangeBatch? VariableChanges { get; init; }

    public List<WiredUserMovementSnapshot> UserMoves { get; } = [];
    public List<WiredFloorItemMovementSnapshot> FloorItemMoves { get; } = [];
    public List<WiredWallItemMovementSnapshot> WallItemMoves { get; } = [];

    /// <summary>Whether each furni this action moved stood in a hidden area before its first move.</summary>
    internal Dictionary<RoomObjectId, bool> HiddenBeforeMove { get; } = [];

    // The area hiders on when this action first moved a furni (null until then).
    private List<FurnitureAreaHideLogic>? _areaHiders;
    public List<WiredUserDirectionSnapshot> UserDirections { get; } = [];
    public List<(RoomObjectId, StuffDataSnapshot)> FloorItemStateUpdates { get; } = [];
    public List<(RoomObjectId, string)> WallItemStateUpdates { get; } = [];

    /// <summary>
    /// Sets a furni to a state for a wired effect. A furni already in that state is left alone:
    /// Habbo sends no state update for it and "Furni state changes" does not fire, whether Toggle
    /// To Random State drew its current state (5 of 12 draws), Toggle Furni State met a furni
    /// without states, or Match Snapshot found it as saved (3 of 3; official client capture
    /// 2026-10-24, wired lab).
    /// </summary>
    public async Task ProcessItemStateUpdateAsync(IRoomItem item, int state)
    {
        if (item is null || !item.Logic.CanChangeState() || item.Logic.GetState() == state)
            return;

        try
        {
            await item.Logic.SetStateAsync(state, false);

            switch (item)
            {
                case IRoomFloorItem:
                    FloorItemStateUpdates.Add((item.ObjectId, item.Logic.StuffData.GetSnapshot()));
                    break;
                case IRoomWallItem:
                    WallItemStateUpdates.Add((item.ObjectId, item.Logic.GetLegacyString()));
                    break;
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning(
                ex,
                "Wired could not set state {State} on item {ItemId} in room {RoomId}",
                state,
                item.ObjectId,
                _roomGrain.RoomId
            );
        }
    }

    private void NoteHiddenBeforeMove(IRoomItem item)
    {
        if (HiddenBeforeMove.ContainsKey(item.ObjectId))
            return;

        _areaHiders ??= FurniModule.GetActiveAreaHiders();
        HiddenBeforeMove[item.ObjectId] = FurniModule.IsHidden(item, _areaHiders);
    }

    public async Task<bool> TryMoveFloorItemAsync(
        IRoomFloorItem floorItem,
        int x,
        int y,
        Altitude? z = null,
        Rotation? rotation = null
    ) =>
        // A layout with nothing planned on it is the room as it stands: the check a planned move
        // was given, asked again now.
        new WiredGhostLayout(MapModule, FurniModule).CanMove(
            floorItem,
            x,
            y,
            rotation ?? floorItem.Rotation,
            Policy
        ) && await ProcessFloorItemMovementAsync(floorItem, MapModule.ToIdx(x, y), z, rotation);

    public async Task<bool> ProcessFloorItemMovementAsync(
        IRoomFloorItem floorItem,
        int tileIdx,
        Altitude? z,
        Rotation? rot,
        bool carryStanding = false
    )
    {
        if (floorItem is null)
            return false;

        try
        {
            var (sourceX, sourceY, sourceZ) = (floorItem.X, floorItem.Y, floorItem.Z);
            var sourceIdx = MapModule.ToIdx(sourceX, sourceY);
            var carried = CollectCarriedAvatars(floorItem, carryStanding);

            if (Policy.MovePhysics.HasFlag(WiredMovePhysicsFlags.KeepAltitude))
                z ??= floorItem.Z;

            // A projectile addon speaks only for the furni it picked as projectiles, or for every
            // furni the stack moves.
            var projectile =
                Policy.Projectile is { } settings
                && (settings.AllMoved || settings.ProjectileIds.Contains(floorItem.ObjectId))
                    ? settings
                    : null;
            var (flightToX, flightToY) = MapModule.GetTileXY(tileIdx);
            var (flightX, flightY) = (flightToX - sourceX, flightToY - sourceY);

            // As any wired turn (WiredMovePlan.TryMove), one the furni cannot make is not made.
            if (
                projectile?.RotateBy is { } system
                && WiredDirections.Resolve(system, flightX, flightY) is { } facing
                && floorItem.Definition.CanFace(facing.Rotate(projectile.RotationOffset))
            )
                rot = facing.Rotate(projectile.RotationOffset);

            NoteHiddenBeforeMove(floorItem);

            // Through the furni module, so the item's logic hears of the move as it would from a
            // player; only the announcing stays here, batched into the action's one packet.
            if (
                !await FurniModule.MoveFloorItemAsync(
                    AsActionContext(),
                    floorItem,
                    tileIdx,
                    z,
                    rot,
                    announce: false,
                    CancellationToken
                )
            )
                return false;

            if (projectile is not null)
                await TurnShootersAsync(projectile, flightX, flightY);

            if (projectile is not null)
                WiredSystem.BeginProjectileFlight(
                    floorItem.ObjectId,
                    sourceX,
                    sourceY,
                    sourceZ.ToInt(),
                    floorItem.X,
                    floorItem.Y,
                    floorItem.Z.ToInt(),
                    GetAnimationTime()
                );

            FloorItemMoves.Add(
                new()
                {
                    ObjectId = floorItem.ObjectId,
                    SourceX = sourceX,
                    SourceY = sourceY,
                    SourceZ = sourceZ,
                    TargetX = floorItem.X,
                    TargetY = floorItem.Y,
                    TargetZ = floorItem.Z,
                    Rotation = floorItem.Rotation,
                    AnimationTime = GetAnimationTime(),
                    // The movement curve addon outranks the projectile's own trajectory.
                    CurveStrength = Policy.JumpStrength ?? projectile?.CurveStrength,
                    OvershootDistance = projectile?.Distance switch
                    {
                        WiredProjectileDistanceType.Overshoot => projectile.DistanceTiles,
                        // The tiles still missing from the distance it always flies.
                        WiredProjectileDistanceType.Fixed => projectile.DistanceTiles
                            - Math.Max(Math.Abs(flightX), Math.Abs(flightY)),
                        _ => null,
                    },
                }
            );

            if (carried.Count > 0)
            {
                var dx = floorItem.X - sourceX;
                var dy = floorItem.Y - sourceY;

                foreach (var avatar in carried)
                {
                    // Someone stepping onto the furni is on it already and is carried from that
                    // tile; someone stepping off it is left (official client capture 2026-12-27,
                    // lab ctx79 and ctx80, 2/2 each).
                    var (onX, onY) = MapModule.TileXYOf(avatar);
                    var (targetX, targetY) = (onX + dx, onY + dy);

                    if (!MapModule.InBounds(targetX, targetY))
                        continue;

                    if (dx == 0 && dy == 0)
                    {
                        await CarryInPlaceAsync(avatar);

                        continue;
                    }

                    await CarryUserAsync(avatar, MapModule.ToIdx(targetX, targetY));
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            Logger.LogWarning(
                ex,
                "Wired could not move item {ItemId} to tile {TileIdx} in room {RoomId}",
                floorItem.ObjectId,
                tileIdx,
                _roomGrain.RoomId
            );

            return false;
        }
    }

    /// <summary>A wall move that leaves the wall item where it is: its source is its target.</summary>
    public void AnnounceWallItemInPlace(IRoomWallItem wallItem) =>
        WallItemMoves.Add(
            new()
            {
                ObjectId = wallItem.ObjectId,
                IsDirectionRight = wallItem.Rotation != Rotation.South,
                SourceX = wallItem.X,
                SourceY = wallItem.Y,
                SourceOffsetX = wallItem.WallOffset,
                SourceOffsetY = (int)wallItem.Z,
                TargetX = wallItem.X,
                TargetY = wallItem.Y,
                TargetOffsetX = wallItem.WallOffset,
                TargetOffsetY = (int)wallItem.Z,
                AnimationTime = GetAnimationTime(),
            }
        );

    /// <summary>
    /// A wall item turned onto the other wall side goes out as its own item update, not as a
    /// wall move: Move and Rotate with a rotation sent the wall item's ItemUpdate each firing
    /// and no WiredMovements (official client capture 2026-10-24T17-49-51, W1 lab action.4.B11,
    /// 2/2; without a rotation it was a wall move, action.4.X11).
    /// </summary>
    public async Task TurnWallItemAsync(IRoomWallItem wallItem, WallPosition to)
    {
        try
        {
            await FurniModule.MoveWallItemAsync(
                AsActionContext(),
                wallItem,
                to.X,
                to.Y,
                to.Z,
                to.WallOffset,
                to.Rotation,
                announce: true,
                CancellationToken
            );
        }
        catch (Exception ex)
        {
            Logger.LogWarning(
                ex,
                "Wired could not turn wall item {ItemId} in room {RoomId}",
                wallItem.ObjectId,
                _roomGrain.RoomId
            );
        }
    }

    /// <summary>
    /// A wall item's state sent as it is, changed or not: Match Snapshot restoring a wall item
    /// sends its ItemsStateUpdate every firing (official client capture 2026-10-24T17-49-51, W1
    /// lab action.3.B11, 2/2, the item in its saved state both times).
    /// </summary>
    public void AnnounceWallItemState(IRoomWallItem wallItem) =>
        WallItemStateUpdates.Add((wallItem.ObjectId, wallItem.Logic.GetLegacyString()));

    public async Task ProcessWallItemMovementAsync(
        IRoomWallItem wallItem,
        int x,
        int y,
        Altitude z,
        Rotation rot,
        int wallOffset
    )
    {
        if (wallItem is null)
            return;

        try
        {
            var (sourceX, sourceY, sourceZ, sourceOffset) = (
                wallItem.X,
                wallItem.Y,
                wallItem.Z,
                wallItem.WallOffset
            );

            NoteHiddenBeforeMove(wallItem);

            if (
                await FurniModule.MoveWallItemAsync(
                    AsActionContext(),
                    wallItem,
                    x,
                    y,
                    z,
                    wallOffset,
                    rot,
                    announce: false,
                    CancellationToken
                )
            )
            {
                WallItemMoves.Add(
                    new()
                    {
                        ObjectId = wallItem.ObjectId,
                        IsDirectionRight = wallItem.Rotation != Rotation.South,
                        SourceX = sourceX,
                        SourceY = sourceY,
                        SourceOffsetX = sourceOffset,
                        SourceOffsetY = (int)sourceZ,
                        TargetX = wallItem.X,
                        TargetY = wallItem.Y,
                        TargetOffsetX = wallItem.WallOffset,
                        TargetOffsetY = (int)wallItem.Z,
                        AnimationTime = GetAnimationTime(),
                    }
                );
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning(
                ex,
                "Wired could not move wall item {ItemId} in room {RoomId}",
                wallItem.ObjectId,
                _roomGrain.RoomId
            );
        }
    }

    /// <summary>
    /// Whether "move through users" lets a moved user onto the tile: only past the users the
    /// movement physics addon's user source names (every user unless narrowed).
    /// </summary>
    private bool CanMoveThroughUsersAt(int tileIdx) =>
        Policy.MovePhysics.HasFlag(WiredMovePhysicsFlags.MoveThroughUsers)
        && (
            Policy.MoveThroughUserIds is not { } passable
            || AvatarModule.GetAvatarsOnTile(tileIdx).All(x => passable.Contains(x.ObjectId))
        );

    public Task<bool> ProcessUserMovementAsync(
        IRoomAvatar avatar,
        int tileIdx,
        SlideAvatarMoveType moveType
    ) => ProcessUserMovementAsync(avatar, tileIdx, moveType, instant: false);

    public async Task<bool> ProcessUserMovementAsync(
        IRoomAvatar avatar,
        int tileIdx,
        SlideAvatarMoveType moveType,
        bool instant
    )
    {
        if (avatar is null)
            return false;

        try
        {
            var map = MapModule;

            if (!map.InBounds(tileIdx))
                return false;

            // Already there, or stepping there: nothing moves and a walk goes on (official client
            // capture 2026-12-27, lab ctx75 w0ONTO and w2ONTO, Move User To Furni).
            if (map.TileOf(avatar) == tileIdx)
                return true;

            // A teleport puts the avatar down at once instead of walking it there, so users already
            // on the tile are no obstacle: every user a selection picked can be teleported onto
            // one furni. A slide or a move still stops at a user unless the movement physics let
            // it through, and a closed tile or a furni that cannot be stood on refuses either.
            // "Move through users" lets it past users only: the furni and the tile still decide.
            if (
                !map.CanAvatarWalk(
                    avatar,
                    tileIdx,
                    true,
                    ignoreAvatars: moveType == SlideAvatarMoveType.None
                        || CanMoveThroughUsersAt(tileIdx)
                )
            )
                return false;

            var (sourceX, sourceY, sourceZ) = (avatar.X, avatar.Y, avatar.Z);
            var postureOffset = avatar.PostureOffset;

            // What wired decides is above: whether its movement policy lets the avatar go there.
            // Putting it there is the avatar module's; only the announcing stays here, batched
            // into the action's one packet.
            await AvatarModule.RelocateAvatarAsync(avatar, tileIdx, CancellationToken);

            AddUserMove(
                avatar,
                sourceX,
                sourceY,
                sourceZ,
                postureOffset,
                moveType,
                instant ? 0 : GetAnimationTime()
            );

            return true;
        }
        catch (Exception ex)
        {
            Logger.LogWarning(
                ex,
                "Wired could not move avatar {ObjectId} to tile {TileIdx} in room {RoomId}",
                avatar.ObjectId,
                tileIdx,
                _roomGrain.RoomId
            );

            return false;
        }
    }

    /// <summary>
    /// A wired move of a user who may be walking: a standing user slides, and a walking one is
    /// moved as a walk (move type 0) from where the step under way began, facing the way they walk.
    /// The walk goes on from there or ends, as <paramref name="walk"/> says; moved off its last step
    /// it ends whatever it says (official client capture 2026-10-14, Move/Rotate User; 2026-12-27,
    /// lab ctx75 to ctx78, ctx81, ctx82, ctx86 and ctx87).
    /// </summary>
    public async Task<bool> ProcessUserPushAsync(
        IRoomAvatar avatar,
        int tileIdx,
        WiredUserWalkModeType walk = WiredUserWalkModeType.KeepWalkingIfCloser
    )
    {
        if (avatar is null || !MapModule.InBounds(tileIdx))
            return false;

        if (!avatar.IsWalking)
            return await ProcessUserMovementAsync(avatar, tileIdx, SlideAvatarMoveType.Slide);

        var keepsWalking =
            avatar.TilePath.Count > 0
            && avatar.GoalTileId != tileIdx
            && MapModule.TileOf(avatar) != tileIdx
            && (
                walk == WiredUserWalkModeType.KeepWalking
                || (
                    walk == WiredUserWalkModeType.KeepWalkingIfCloser
                    && AvatarModule.IsCloserToGoal(avatar, tileIdx)
                )
            );

        return keepsWalking
            ? await PushOffStepAsync(avatar, tileIdx)
            : await ProcessUserMovementAsync(avatar, tileIdx, SlideAvatarMoveType.Move);
    }

    /// <summary>
    /// Takes a user along with the furni they are on. A walk goes on for one step before it is asked
    /// whether that is still closer, and ends there when it is not (official client capture
    /// 2026-12-27, lab ctx79, ctx80, ctx83 and ctx87: carried to where the way was 17.5 they walked
    /// on, where it was 18 they stood after a step).
    /// </summary>
    private async Task CarryUserAsync(IRoomAvatar avatar, int tileIdx)
    {
        if (!avatar.IsWalking || avatar.TilePath.Count == 0 || avatar.GoalTileId == tileIdx)
        {
            await ProcessUserPushAsync(avatar, tileIdx);

            return;
        }

        var longestWay = AvatarModule.LongestCloserWay(avatar);

        if (await PushOffStepAsync(avatar, tileIdx))
            AvatarModule.EndWalkAfterNextStepIfFurther(avatar, tileIdx, longestWay);
    }

    /// <summary>
    /// Moves a walking user off the step they are taking, and says so; the walk goes on from there.
    /// </summary>
    private async Task<bool> PushOffStepAsync(IRoomAvatar avatar, int tileIdx)
    {
        if (
            !MapModule.CanAvatarWalk(
                avatar,
                tileIdx,
                true,
                ignoreAvatars: CanMoveThroughUsersAt(tileIdx)
            )
        )
            return false;

        var (sourceX, sourceY, sourceZ) = (avatar.X, avatar.Y, avatar.Z);
        var postureOffset = avatar.PostureOffset;

        await AvatarModule.PushWalkingAvatarAsync(avatar, tileIdx, CancellationToken);

        AddUserMove(
            avatar,
            sourceX,
            sourceY,
            sourceZ,
            postureOffset,
            SlideAvatarMoveType.Move,
            GetAnimationTime()
        );

        return true;
    }

    /// <summary>Turns a projectile's shooters, head and body, to face the way it flies.</summary>
    private async Task TurnShootersAsync(WiredProjectileSettings projectile, int dx, int dy)
    {
        if (
            projectile.ShooterIds.Count == 0
            || WiredDirections.Resolve(projectile.ShooterDirections, dx, dy) is not { } facing
        )
            return;

        foreach (var shooterId in projectile.ShooterIds)
        {
            if (AvatarModule.TryGetAvatar(shooterId, out var shooter))
                await ProcessUserDirectionAsync(shooter, facing, facing);
        }
    }

    public Task ProcessUserDirectionAsync(IRoomAvatar avatar, Rotation body, Rotation head)
    {
        if (avatar is null)
            return Task.CompletedTask;

        // A seat holds its sitter's direction: the turn is announced, but the user keeps facing
        // the way the seat does, and the next turn starts from there again (official client
        // capture 2026-10-24, rotation 9 on a sitter facing 4: WiredMovements body 5, UserUpdate
        // body 4, the next fire 5 again, 2/2). A bed holding its sleeper: inference.
        if (!avatar.HasStatus(AvatarStatusType.Sit, AvatarStatusType.Lay))
        {
            avatar.SetBodyRotation(body);
            avatar.SetHeadRotation(head);
            avatar.MarkDirty();
        }

        UserDirections.Add(
            new()
            {
                ObjectId = avatar.ObjectId,
                BodyRotation = body,
                HeadRotation = head,
            }
        );

        return Task.CompletedTask;
    }

    /// <summary>
    /// The placeholders a signal or stack call from here carries on: what this stack's own read
    /// now, over the ones it was carried.
    /// </summary>
    public async Task<Dictionary<string, string>> ResolvePlaceholdersToCarryAsync(
        CancellationToken ct
    )
    {
        var carried = new Dictionary<string, string>(CarriedPlaceholders, StringComparer.Ordinal);

        foreach (var placeholder in Policy.TextPlaceholders)
        {
            if (placeholder.Token.Length == 0)
                continue;

            try
            {
                carried[placeholder.Token] = await placeholder.ApplyAsync(
                    this,
                    placeholder.Token,
                    ct
                );
            }
            catch (Exception ex)
            {
                Logger.LogWarning(
                    ex,
                    "A wired text placeholder failed in room {RoomId}",
                    _roomGrain.RoomId
                );
            }
        }

        return carried;
    }

    public async Task<string> FormatTextAsync(string text, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        // The room's Global Placeholder add-ons reach every stack, after the stack's own.
        var globals = WiredSystem.GlobalPlaceholders.ToList();

        if (
            Policy.TextPlaceholders.Count == 0
            && CarriedPlaceholders.Count == 0
            && globals.Count == 0
        )
            return text;

        foreach (var placeholder in WiredPlaceholderText.HighestIdPerName(Policy.TextPlaceholders))
        {
            try
            {
                text = await placeholder.ApplyAsync(this, text, ct);
            }
            catch (Exception ex)
            {
                Logger.LogWarning(
                    ex,
                    "A wired text placeholder failed in room {RoomId}",
                    _roomGrain.RoomId
                );
            }
        }

        foreach (var (token, value) in CarriedPlaceholders)
            text = text.Replace(token, value, StringComparison.Ordinal);

        foreach (var global in globals)
            text = await global.ApplyAsync(this, text, ct);

        // Placeholders expand the text, and a box can repeat one many times over.
        // Cut by hand rather than through ClientText.Truncate, which also trims: the text is
        // the box's own, spacing included, and only its length is capped here.
        var maxLength = WiredConfig.StringParamMaxLength;

        return text.Length > maxLength ? text[..maxLength] : text;
    }

    public ActionContext AsActionContext() => ActionContext.CreateForWired(_roomGrain.RoomId);

    // Wired effects run inside a room tick and carry no token of their own.
    public Task SendComposerToRoomAsync(IComposer composer) =>
        Room.SendComposerToRoomAsync(composer, CancellationToken.None);

    /// <summary>
    /// A carried avatar whose furni only went up or down rides along on its tile, as one slide
    /// with the furni's animation time (official client capture 2026-10-17T18-25-30: a sitter's
    /// seat raised and lowered by wired, "23,23,0.55 -> 23,23,0.65" slides 14/14); left to the next
    /// avatar tick it was put at its new height at once, ahead of the furni. Someone stepping onto
    /// it is walked the rest of the step to its new height, also when that is the height they came
    /// from, and their walk goes on (2026-12-27, lab ctx84, 4/4).
    /// </summary>
    private async Task CarryInPlaceAsync(IRoomAvatar avatar)
    {
        var (x, y, z) = (avatar.X, avatar.Y, avatar.Z);
        var postureOffset = avatar.PostureOffset;

        if (avatar.IsWalking && avatar.NextTileId >= 0)
        {
            await AvatarModule.ProcessNextAvatarStepAsync(avatar, CancellationToken);
            avatar.RemoveStatus(AvatarStatusType.Move);
            avatar.MarkDirty();

            AddUserMove(
                avatar,
                x,
                y,
                z,
                postureOffset,
                SlideAvatarMoveType.Move,
                GetAnimationTime()
            );

            return;
        }

        MapModule.UpdateHeightForAvatar(avatar);

        if (avatar.Z == z)
            return;

        AddUserMove(avatar, x, y, z, postureOffset, SlideAvatarMoveType.Slide, GetAnimationTime());
    }

    /// <summary>
    /// Says a wired move of an avatar, from where it stood to where it stands now. Both heights
    /// are where the avatar is drawn: its floor plus the posture it had when the move began, a
    /// sitter at its seat's sit height (2026-10-17T18-25-30: a seat at 0.0 with "sit 0.55" slides
    /// from 0.55; a stander stepping onto a seat at 0.3 slides to 0.3). Its UserUpdates say "wf"
    /// until the slide is over.
    /// </summary>
    private void AddUserMove(
        IRoomAvatar avatar,
        int sourceX,
        int sourceY,
        Altitude sourceZ,
        Altitude postureOffset,
        SlideAvatarMoveType moveType,
        int animationTime
    )
    {
        UserMoves.Add(
            new()
            {
                ObjectId = avatar.ObjectId,
                SourceX = sourceX,
                SourceY = sourceY,
                SourceZ = sourceZ + postureOffset,
                TargetX = avatar.X,
                TargetY = avatar.Y,
                TargetZ = avatar.Z + postureOffset,
                MoveType = moveType,
                AnimationTime = animationTime,
                BodyDirection = avatar.Rotation,
                HeadDirection = avatar.HeadRotation,
                JumpPower = Policy.JumpStrength ?? avatar.JumpPower,
            }
        );

        avatar.BeginWiredMove(_roomGrain.NowMs() + animationTime);
    }

    private int GetAnimationTime() =>
        Policy.AnimationMode == WiredAnimationModeType.Instant ? 0 : Policy.AnimationTimeMs;

    /// <summary>
    /// Avatars the "carry users" addon drags along with a moving item; without it, with
    /// <paramref name="carryStanding"/>, the avatars standing on the item.
    /// </summary>
    private List<IRoomAvatar> CollectCarriedAvatars(IRoomFloorItem floorItem, bool carryStanding)
    {
        var carried = new List<IRoomAvatar>();

        if (Policy.CarryUsers is null && carryStanding)
        {
            carried.AddRange(AvatarModule.GetAvatarsOnItem(floorItem, standingOnIt: true));

            return carried;
        }

        if (Policy.CarryUsers is not { } carryMode)
            return carried;

        carried.AddRange(
            AvatarModule
                .GetAvatarsOnItem(
                    floorItem,
                    standingOnIt: carryMode == WiredCarryUserType.StandingOnFurni
                )
                .Where(avatar => Policy.CarryUserIds?.Contains(avatar.ObjectId) ?? true)
        );

        return carried;
    }
}
