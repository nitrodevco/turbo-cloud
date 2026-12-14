using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// A furni that rolls when it is kicked, the client's <c>furniture_pushable</c>: the footballs
/// (<c>fball_ball</c> and its numbered kinds), the ice hockey puck (<c>es_puck</c>), the Battle
/// Banzai puck (<c>bb_puck</c>), the beach ball (<c>bw_bball</c>) and the furni that are a
/// football under another look (<c>yarn</c>, <c>wildwest_weed</c>, <c>xmas_c18_snowfootball</c>,
/// <c>wisp_c23_lilwisp</c>, <c>disco_c26_glitterball</c>). It goes one tile at a time on the
/// room's timers, turns when its way is shut and stops when no way is open.
/// <para>
/// What differs between them is their definition's. A kick sends it the tiles its custom params
/// start with ("6,1,0.5,0.5" a football, "9,0,0.2,0.8" the hockey puck, "4,1,0.5,0.1" the beach
/// ball: the football's 6 was seen on Habbo, the others follow it by inference; what the other
/// numbers mean is not known and they are not read), <see cref="DEFAULT_KICK_TILES"/> with none.
/// The Banzai puck is told by its extra data (<see cref="PushableData"/>).
/// </para>
/// <para>
/// A football is played with no game and no counter (checked on Habbo by hand 2026-12-11,
/// <c>docs/room-games.md</c>). How it moves is Habbo's, captured from the official client with
/// <c>fball_ball</c> on 2026-12-13 (WIN63-202611201617; <c>docs/room-games.md</c>, <i>How a
/// football moves</i>, has the captures):
/// </para>
/// <list type="bullet">
/// <item>A walk that ends on the ball kicks it the way the walker steps; a walk through it
/// pushes it one tile on at every step, so the walker dribbles it along. A walk that ends one
/// tile past where the ball lay stops with the ball underfoot: the last step does not push it.
/// </item>
/// <item>Stepping off a ball one stands on sends it the other way: a kick for a single step, one
/// tile for a longer walk.</item>
/// <item>A use from its tile or one beside it rolls it <see cref="USE_STEPS"/> tiles the way the
/// user faces; from further away it does nothing.</item>
/// <item>A roll slows down: with n steps left after one, that step is at speed n (1 for the last
/// two), the next comes <see cref="STEP_MS"/> / speed after it, and the ball turns to face the
/// way it rolls.</item>
/// <item>A wall, furni nothing stacks on, a surface more than <see cref="MAX_RISE"/> above it and
/// the back or side of a goal turn it: straight back from a straight roll, to the open one of
/// the two quarter turns from a diagonal one (either, when both are open), straight back when
/// neither is. The turn is one of the roll's steps, taken at once and never shown: a kick into a
/// wall three tiles off goes three tiles and two back. So a one-tile push never turns.</item>
/// <item>An avatar in its way stops it, turns it as a wall would, or lets it through
/// (<see cref="AVATAR_STOPS_IN_100"/>, <see cref="AVATAR_TURNS_IN_100"/> and the rest in a
/// hundred: 33, 23 and 20 of 76 double-clicks with the user in the ball's way).</item>
/// </list>
/// Its state is the client's (<c>FurniturePushableLogic.js</c>): the tens are how many times
/// faster than <see cref="STEP_MS"/> a tile it slides, the ones the frame it shows, and Habbo
/// sends the speed for both (55, 44, 33, 22, 11, 11 for a kick). The client stops the animation
/// itself when the ball stops moving, so nothing is sent when a roll ends and the state stays.
/// Inference: a ball closed in on every side stops; the hockey puck and the others slow down as
/// the football does; the goals are Arcturus Morningstar's.
/// <para>
/// The Banzai puck as Habbo plays it (official client capture 2026-10-26, session 012541
/// t 1465.6-1466.8, 1500.1-1500.6, 1546.6-1547.6; 3/3 kicks): a player walking onto it kicks it
/// on in the way they walk, one tile at a time (an ObjectUpdate each, ~100-170 ms apart); off a
/// wall, the void or a player it comes straight back the way it came; it may leave the field and
/// stop on other furni. Each Banzai tile it lands on is one step of the kicker's team, sent on
/// the room's next 500 ms beat, and so is the tile it was kicked from. Its own state stays 0.
/// Inference: it goes the 6 tiles its custom params start with, as every pushable does (the
/// captured kicks went 5, 5 and 4), at an even 150 ms, its extra data's, a turn costs it no
/// step, and a diagonal kick that meets a wall comes back diagonally (the one capture slid along
/// it instead).
/// </para>
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurniturePushableLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    // The client's logic name without its "furniture_", so the gamedata import gives it to
    // every furniture_pushable it makes.
    public const string LOGIC_NAME = "pushable";

    /// <summary>The tiles of a kick for a definition whose custom params name none.</summary>
    public const int DEFAULT_KICK_TILES = 6;

    public const int USE_STEPS = 3;
    public const int DRIBBLE_STEPS = 1;

    /// <summary>A tile at speed 1; at speed n a tile takes an nth of it.</summary>
    public const int STEP_MS = 500;

    public const double MAX_RISE = 1.65;

    /// <summary>Out of a hundred, how often an avatar in a football's way ends its roll.</summary>
    public const int AVATAR_STOPS_IN_100 = 45;

    /// <summary>Out of a hundred, how often an avatar in a football's way turns it.</summary>
    public const int AVATAR_TURNS_IN_100 = 30;

    /// <summary>
    /// How long after a push the walker's next step still counts as the same dribble: a walk
    /// step and a half. Inference; on Habbo the steps of one walk were all that was seen.
    /// </summary>
    private const int DRIBBLE_CHAIN_MS = 750;

    private const string GOAL_SCORED = "footballgoalscored";
    private const string GOAL_SCORED_IN_ROOM = "footballgoalscoredinroom";

    // A field, so a test can script the roll (RoomSetup.UseRandom).
    private readonly Random _random = Random.Shared;

    /// <summary>How its definition says it is played; read once.</summary>
    private PushableData? _data;

    /// <summary>The tiles of a kick; read once.</summary>
    private int? _kickTiles;

    private Rotation _heading = Rotation.None;
    private int _stepsLeft;

    /// <summary>The avatar whose kick it rolls from.</summary>
    private RoomObjectId _kickerId;

    /// <summary>The pushes of the dribble under way, one a walker's step.</summary>
    private int _dribbles;

    private long _dribbledAtMs;

    /// <summary>It has steps of a roll still to take.</summary>
    public bool IsRolling => _stepsLeft > 0;

    private PushableData Data =>
        _data ??= FurnitureExtraDataSections.Read<PushableData>(
            _ctx.RoomObject.ExtraData,
            _ctx.Definition.ExtraData,
            PushableData.SECTION,
            Logger
        ) ?? new PushableData();

    /// <summary>
    /// The tiles a kick sends it: the first number of its definition's custom params, else
    /// <see cref="DEFAULT_KICK_TILES"/>.
    /// </summary>
    private int KickTiles =>
        _kickTiles ??=
            int.TryParse(
                (_ctx.Definition.CustomParams ?? string.Empty).Split(',')[0].Trim(),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var listed
            )
            && listed > 0
                ? listed
                : DEFAULT_KICK_TILES;

    /// <summary>A walker pushed it a step ago: their next step goes on with the same dribble.</summary>
    private bool IsDribbled => _dribbles > 0 && NowMs() - _dribbledAtMs <= DRIBBLE_CHAIN_MS;

    public override FurnitureUsageType GetUsagePolicy() =>
        Data.PlaysBanzai ? FurnitureUsageType.Nobody : FurnitureUsageType.Everybody;

    public override async Task OnWalkOnAsync(IRoomAvatarContext ctx, CancellationToken ct)
    {
        await base.OnWalkOnAsync(ctx, ct);

        if (!AvatarModule.TryGetAvatar(ctx.ObjectId, out var avatar))
            return;

        // The step onto it is starting: the avatar still stands on the tile it comes from.
        var heading = HeadingFrom(avatar.X, avatar.Y);

        if (Data.PlaysBanzai)
        {
            if (heading == Rotation.None)
                heading = avatar.Rotation;

            if (heading == Rotation.None)
                return;

            Roll(ctx.ObjectId, heading, KickTiles);

            // The tile it was kicked from went with the kicker's step (t 1466.06, 1500.05).
            await StepBanzaiTileAsync(ct);
            await GameSystem.SendGameFurniAsync(ct);

            return;
        }

        if (heading == Rotation.None)
            return;

        if (avatar.GoalTileId != _ctx.GetTileIdx())
        {
            Dribble(ctx.ObjectId, heading);

            return;
        }

        // The walk ends on it. A ball at rest is kicked; one the walker has been dribbling is
        // pushed on once more, but one they pushed here with their first push stays underfoot.
        if (!IsDribbled)
            Roll(ctx.ObjectId, heading, KickTiles);
        else if (_dribbles > 1)
            Dribble(ctx.ObjectId, heading);
        else
            _dribbles = 0;
    }

    public override async Task OnWalkOffAsync(IRoomAvatarContext ctx, CancellationToken ct)
    {
        await base.OnWalkOffAsync(ctx, ct);

        if (
            Data.PlaysBanzai
            || IsRolling
            || !AvatarModule.TryGetAvatar(ctx.ObjectId, out var avatar)
        )
            return;

        var next = avatar.NextTileId;

        // Moved off without a step (a wired teleport, a bot picked up): nothing kicks the ball.
        if (next < 0)
            return;

        Roll(
            ctx.ObjectId,
            HeadingFrom(MapModule.GetX(next), MapModule.GetY(next)),
            avatar.GoalTileId == next ? KickTiles : DRIBBLE_STEPS
        );
    }

    public override Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (Data.PlaysBanzai || !AvatarModule.TryGetPlayer(ctx.PlayerId, out var player))
            return Task.CompletedTask;

        if (
            Math.Abs(player.X - _ctx.RoomObject.X) > 1
            || Math.Abs(player.Y - _ctx.RoomObject.Y) > 1
        )
            return Task.CompletedTask;

        Roll(player.ObjectId, player.Rotation, USE_STEPS);

        return Task.CompletedTask;
    }

    public override async Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        TimerSystem.Cancel(_ctx.ObjectId);
        _stepsLeft = 0;
        _dribbles = 0;

        // Nothing puts the state of its last step back in the room (the client stops the ball
        // itself), so it is put back here: it is not kept rolling in the inventory.
        if (GetState() != 0)
            await SetStateAsync(0, refresh: false);

        await base.OnPickupAsync(ctx, ct);
    }

    /// <summary>The way from a tile to the ball's; none from its own.</summary>
    private Rotation HeadingFrom(int x, int y) =>
        (x, y) == (_ctx.RoomObject.X, _ctx.RoomObject.Y)
            ? Rotation.None
            : RotationExtensions.FromPoints(x, y, _ctx.RoomObject.X, _ctx.RoomObject.Y);

    /// <summary>A walker's step pushes it one tile on.</summary>
    private void Dribble(RoomObjectId walkerId, Rotation heading)
    {
        _dribbles = IsDribbled ? _dribbles + 1 : 1;
        _dribbledAtMs = NowMs();

        Roll(walkerId, heading, DRIBBLE_STEPS);
    }

    /// <summary>
    /// Sets it rolling <paramref name="steps"/> tiles; a roll under way is replaced. The first
    /// step comes at once, or after the step time of its own when it has one.
    /// </summary>
    private void Roll(RoomObjectId kickerId, Rotation heading, int steps)
    {
        if (steps <= 0 || heading == Rotation.None)
            return;

        _kickerId = kickerId;
        _heading = heading;
        _stepsLeft = steps;

        TimerSystem.Schedule(_ctx.ObjectId, Data.StepMs ?? 0, MoveAsync);
    }

    /// <summary>Whether it may roll onto the next tile <paramref name="heading"/>.</summary>
    private bool CanGo(Rotation heading)
    {
        var ball = _ctx.RoomObject;
        var direction = MapModule.GetDirectionOffset(heading);
        var (x, y) = (ball.X + direction.dx, ball.Y + direction.dy);

        // The puck rolls over the field, whose tiles take nothing stacked on them (bb_patch1 is
        // not stackable), and an avatar is a wall to it.
        if (Data.PlaysBanzai)
            return FurniModule.CanPlaceFloorItem(ball, x, y, ball.Rotation, item =>
                    item.Logic is FurnitureBattleBanzaiTileLogic
                ) && !AvatarModule.GetAvatarsOnTile(MapModule.ToIdx(x, y)).Any();

        if (!FurniModule.CanPlaceFloorItem(ball, x, y, ball.Rotation))
            return false;

        if (MapModule.GetTileHeight(MapModule.ToIdx(x, y)) - ball.Z > MAX_RISE)
            return false;

        return GoalAt(x, y) is not { } goal
            || goal.Covers(ball.X, ball.Y)
            || goal.Admits(direction);
    }

    /// <summary>
    /// The way it turns when <paramref name="heading"/> is shut: straight back from a straight
    /// roll and for the puck; from a diagonal one the open one of its two quarter turns (either,
    /// when both are), else straight back. None when every one of them is shut.
    /// </summary>
    private Rotation TurnFrom(Rotation heading)
    {
        var back = heading.Opposite();

        if (!Data.PlaysBanzai && (int)heading % 2 != 0)
        {
            List<Rotation> sides =
            [
                .. new[] { heading.Rotate(-2), heading.Rotate(2) }.Where(CanGo),
            ];

            if (sides.Count > 0)
                return sides[sides.Count > 1 ? _random.Next(sides.Count) : 0];
        }

        return CanGo(back) ? back : Rotation.None;
    }

    /// <summary>What an avatar on the tile ahead does to a football.</summary>
    private AvatarInTheWay MeetAvatar()
    {
        var draw = _random.Next(100);

        if (draw < AVATAR_STOPS_IN_100)
            return AvatarInTheWay.Stops;

        return draw < AVATAR_STOPS_IN_100 + AVATAR_TURNS_IN_100
            ? AvatarInTheWay.Turns
            : AvatarInTheWay.LetsThrough;
    }

    private bool IsAvatarAhead()
    {
        var direction = MapModule.GetDirectionOffset(_heading);

        return AvatarModule
            .GetAvatarsOnTile(
                MapModule.ToIdx(_ctx.RoomObject.X + direction.dx, _ctx.RoomObject.Y + direction.dy)
            )
            .Any();
    }

    private async Task MoveAsync(CancellationToken ct)
    {
        // What shuts its way turns it, and for all but the puck the turn is a step of the
        // roll, taken at once: the next step follows in the same breath.
        while (true)
        {
            if (_stepsLeft <= 0)
                return;

            var shut = !CanGo(_heading);

            if (!shut && !Data.PlaysBanzai && IsAvatarAhead())
            {
                var met = MeetAvatar();

                if (met == AvatarInTheWay.Stops)
                {
                    _stepsLeft = 0;

                    return;
                }

                shut = met == AvatarInTheWay.Turns;
            }

            if (!shut)
                break;

            var turned = TurnFrom(_heading);

            if (turned == Rotation.None)
            {
                _stepsLeft = 0;

                return;
            }

            _heading = turned;

            if (!Data.PlaysBanzai)
                _stepsLeft--;
        }

        var from = (_ctx.RoomObject.X, _ctx.RoomObject.Y);
        var direction = MapModule.GetDirectionOffset(_heading);

        // With n steps left after this one it slides at speed n, the last two at 1.
        var speed = Math.Max(_stepsLeft - 1, 1);
        var delay = Data.StepMs ?? (int)Math.Round(STEP_MS / (double)speed);

        _stepsLeft--;

        // A football's state is how fast it slides and its frame, sent with the move: the
        // ObjectUpdate carries the item's data.
        if (Data.StepMs is null)
            await SetStateAsync(speed * 10 + speed, refresh: false);

        if (
            !await FurniModule.MoveFloorItemAsync(
                ActionContext.System,
                _ctx.RoomObject,
                MapModule.ToIdx(from.X + direction.dx, from.Y + direction.dy),
                null,
                Data.PlaysBanzai ? null : _heading,
                announce: true,
                ct
            )
        )
        {
            _stepsLeft = 0;

            return;
        }

        await OnRolledAsync(from, ct);

        if (_stepsLeft > 0)
            TimerSystem.Schedule(_ctx.ObjectId, delay, MoveAsync);
    }

    /// <summary>It moved a tile, from <paramref name="from"/>.</summary>
    private async Task OnRolledAsync((int X, int Y) from, CancellationToken ct)
    {
        if (Data.PlaysBanzai)
        {
            await StepBanzaiTileAsync(ct);

            GameSystem.SendGameFurniOnBeat();

            return;
        }

        var ball = _ctx.RoomObject;

        if (GoalAt(ball.X, ball.Y) is not { } goal || goal.Covers(from.X, from.Y))
            return;

        foreach (
            var board in FurniModule
                .Items.Select(item => item.Logic)
                .OfType<FurnitureFootballScoreLogic>()
                .Where(board => board.Team == goal.Team)
                .ToList()
        )
            await board.AddGoalAsync();

        await AvatarModule.SetAvatarExpressionAsync(_kickerId, AvatarExpressionType.Wave, ct);

        // "For scoring %limit% goals" for the kicker, and "for goals scored in your room" for
        // the room's owner when someone else scored (Arcturus's FootballGame.onScore).
        if (
            !AvatarModule.TryGetAvatar(_kickerId, out var kicker)
            || kicker is not IRoomPlayer player
        )
            return;

        var ownerId = State.RoomSnapshot?.OwnerId ?? default;

        GameSystem.RecordFacts(
            (player.PlayerId, AchievementSources.ROOM_GAME_ACTION, GOAL_SCORED, 1),
            (
                ownerId,
                AchievementSources.ROOM_GAME_ACTION,
                GOAL_SCORED_IN_ROOM,
                ownerId == player.PlayerId ? 0 : 1
            )
        );
    }

    /// <summary>The kicker's step on the Banzai tile under the puck, if there is one.</summary>
    private async Task StepBanzaiTileAsync(CancellationToken ct)
    {
        var tile = FurniModule
            .Items.OfType<IRoomFloorItem>()
            .Where(item => item.X == _ctx.RoomObject.X && item.Y == _ctx.RoomObject.Y)
            .Select(item => item.Logic)
            .OfType<FurnitureBattleBanzaiTileLogic>()
            .FirstOrDefault();

        if (tile is null)
            return;

        await tile.StepAsync(_kickerId, ct);
    }

    private FurnitureFootballGoalLogic? GoalAt(int x, int y) =>
        FurniModule
            .Items.Select(item => item.Logic)
            .OfType<FurnitureFootballGoalLogic>()
            .FirstOrDefault(goal => goal.Covers(x, y));

    /// <summary>What an avatar on the tile a football rolls onto does to it.</summary>
    private enum AvatarInTheWay
    {
        Stops,
        Turns,
        LetsThrough,
    }
}
