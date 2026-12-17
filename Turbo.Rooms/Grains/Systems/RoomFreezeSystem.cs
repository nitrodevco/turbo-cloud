using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Messages.Outgoing.Room.Session;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.Bot;
using Turbo.Primitives.Rooms.Events.Game;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// Freeze, played on the room's game (<see cref="RoomGameSystem"/>) by the avatars who joined a
/// team through a Freeze gate: the teams, the scores, the counter that owns the game and its end
/// are the game's, and what is Freeze's own is here. The rules are Arcturus Morningstar's
/// (<c>FreezeGame</c>, <c>FreezeGamePlayer</c>, <c>FreezeHandleSnowballExplosion</c>), an
/// inference with no official capture, and every number is an option of <c>RoomConfig</c>:
/// <list type="bullet">
/// <item>A game starts each player with lives and snowballs. A player throws by using a Freeze
/// tile they stand on or beside; the snowball lies for the fuse, then blasts along the field.</item>
/// <item>A player the blast reaches loses a life and stands frozen, then thaws shielded. The
/// thrower's team gains points for an enemy and loses them for a teammate or themselves. Out of
/// lives, a player goes to an exit tile and out of their team.</item>
/// <item>A whole ice block stops the blast and breaks, sometimes leaving a power-up.</item>
/// </list>
/// Unlike Arcturus: the blast stops at a whole block and at the field's edge (there it passes
/// through), the frozen and shield effects are shown (there a room effect is dropped for anyone
/// in a game), and the game ends once one team is left. A held game holds the snowballs, the
/// thaws and the shields with it.
/// </summary>
public sealed class RoomFreezeSystem(RoomGrain roomGrain)
    : RoomGrainComponent(roomGrain),
        IRoomEventListener
{
    private const int NO_EFFECT = 0;

    /// <summary>The state of a tile a snowball blasted: 11000 and the delay it is drawn with.</summary>
    private const int BLAST_STATE = 11000;

    /// <summary>The state of a tile a snowball lies on: a thousand for each tile it will reach.</summary>
    private const int SNOWBALL_STATE_PER_TILE = 1000;

    /// <summary>How often the game looks at its clock while its counter holds it.</summary>
    private const int HELD_RETRY_MS = 250;

    private const string FROZE_A_HABBO = "esa";
    private const string POWER_UP_TAKEN = "freezepowerup";

    // Freeze is no furni; its timer keeps a key no room object has (the game's own are +1, +2).
    private static readonly RoomObjectId AGENDA_TIMER_KEY = int.MinValue + 3;

    private static readonly (int X, int Y)[] STRAIGHT = [(0, -1), (1, 0), (0, 1), (-1, 0)];
    private static readonly (int X, int Y)[] DIAGONAL = [(1, -1), (1, 1), (-1, 1), (-1, -1)];

    private sealed class FreezePlayer
    {
        public required GameTeamType Team { get; init; }
        public int Lives;
        public int Snowballs;
        public int ExtraRange;
        public bool NextDiagonal;
        public bool NextMega;

        /// <summary>Room clock; 0 when not frozen or not shielded.</summary>
        public long FrozenUntilMs;
        public long ShieldUntilMs;
    }

    private sealed record Snowball(
        long DueAtMs,
        RoomObjectId ThrowerId,
        RoomObjectId TileId,
        int Reach,
        bool Diagonal,
        bool Straight
    );

    private readonly Dictionary<RoomObjectId, FreezePlayer> _players = [];
    private readonly List<Snowball> _snowballs = [];

    /// <summary>Blasted tiles and when each shows plain ice again.</summary>
    private readonly Dictionary<RoomObjectId, long> _blastedUntilMs = [];
    private readonly Random _random = Random.Shared;
    private int _teamsAtStart;

    public async Task OnRoomEventAsync(RoomEvent evt, CancellationToken ct)
    {
        switch (evt)
        {
            case GameStartedEvent:
                await StartAsync(ct);
                break;
            case GameEndedEvent:
                await EndAsync(ct);
                break;
            case PlayerLeftEvent left:
                await ForgetAsync(left.ObjectId, ct);
                break;
            case BotRemovedEvent removed:
                await ForgetAsync(removed.ObjectId, ct);
                break;
        }
    }

    public bool IsPlaying(RoomObjectId avatarId) => _players.ContainsKey(avatarId);

    /// <summary>
    /// Freeze is still to be won in the running game: some play it, and not just one team left of
    /// several. A team that started alone plays on until its counter ends the game.
    /// </summary>
    public bool IsUndecided
    {
        get
        {
            var teamsLeft = _players.Values.Select(x => x.Team).Distinct().Count();

            return teamsLeft > 1 || (teamsLeft == 1 && _teamsAtStart == 1);
        }
    }

    public int LivesOf(RoomObjectId avatarId) =>
        _players.TryGetValue(avatarId, out var player) ? player.Lives : 0;

    public int SnowballsOf(RoomObjectId avatarId) =>
        _players.TryGetValue(avatarId, out var player) ? player.Snowballs : 0;

    public int ExtraRangeOf(RoomObjectId avatarId) =>
        _players.TryGetValue(avatarId, out var player) ? player.ExtraRange : 0;

    public bool IsFrozen(RoomObjectId avatarId) =>
        _players.TryGetValue(avatarId, out var player) && player.FrozenUntilMs > 0;

    public bool IsShielded(RoomObjectId avatarId) =>
        _players.TryGetValue(avatarId, out var player) && player.ShieldUntilMs > 0;

    /// <summary>
    /// A player used a Freeze tile: they throw a snowball onto it when they play, are not frozen,
    /// have one to throw, stand on it or beside it, and nothing lies on it already.
    /// </summary>
    public async Task<bool> ThrowAsync(
        RoomObjectId avatarId,
        FurnitureFreezeTileLogic tile,
        CancellationToken ct
    )
    {
        if (
            !GameSystem.IsGameInPlay
            || !_players.TryGetValue(avatarId, out var player)
            || player.FrozenUntilMs > 0
            || player.Snowballs <= 0
            || tile.GetState() != 0
            || !AvatarModule.TryGetAvatar(avatarId, out var avatar)
            || Math.Max(Math.Abs(avatar.X - tile.X), Math.Abs(avatar.Y - tile.Y)) > 1
        )
            return false;

        var mega = player.NextMega;
        var reach = (mega ? RoomConfig.FreezeMaxExtraRange : player.ExtraRange) + 1;

        _snowballs.Add(
            new Snowball(
                NowMs() + RoomConfig.FreezeFuseMs,
                avatarId,
                tile.ObjectId,
                reach,
                Diagonal: mega || player.NextDiagonal,
                Straight: true
            )
        );

        player.Snowballs--;
        player.NextMega = false;
        player.NextDiagonal = false;

        await tile.SetStateAsync(reach * SNOWBALL_STATE_PER_TILE);

        ScheduleAgenda();

        return true;
    }

    /// <summary>
    /// A player stepped onto a broken block: they take the power-up lying on it. False when
    /// nothing was taken (a life past the most a player holds stays lying).
    /// </summary>
    public async Task<bool> TakePowerUpAsync(
        RoomObjectId avatarId,
        FreezePowerUpType powerUp,
        RoomObjectId blockId,
        CancellationToken ct
    )
    {
        if (
            !GameSystem.IsGameInPlay
            || !_players.TryGetValue(avatarId, out var player)
            || !AvatarModule.TryGetAvatar(avatarId, out var avatar)
        )
            return false;

        switch (powerUp)
        {
            case FreezePowerUpType.Range:
                player.ExtraRange = Math.Min(RoomConfig.FreezeMaxExtraRange, player.ExtraRange + 1);
                break;
            case FreezePowerUpType.Snowball:
                player.Snowballs = Math.Min(RoomConfig.FreezeMaxSnowballs, player.Snowballs + 1);
                break;
            case FreezePowerUpType.Diagonal:
                player.NextDiagonal = true;
                break;
            case FreezePowerUpType.Mega:
                player.NextMega = true;
                break;
            case FreezePowerUpType.Life:
                if (player.Lives >= RoomConfig.FreezeMaxLives)
                    return false;

                player.Lives++;
                SendLives(avatar, player);
                break;
            case FreezePowerUpType.Shield:
                await ShieldAsync(avatar, player, ct);
                break;
            default:
                return false;
        }

        await GameSystem.GiveScoreAsync(
            player.Team,
            RoomConfig.FreezePowerUpPoints,
            blockId,
            avatarId,
            0,
            ct
        );

        // "For collecting %limit% Freeze power-ups" (badge_desc_ACH_FreezePowerUp).
        if (avatar is IRoomPlayer taker)
            GameSystem.RecordFacts(
                (taker.PlayerId, AchievementSources.ROOM_GAME_ACTION, POWER_UP_TAKEN, 1)
            );

        return true;
    }

    private async Task StartAsync(CancellationToken ct)
    {
        await ClearAsync(ct);

        for (var team = GameTeamType.Red; team <= GameTeamType.Yellow; team++)
        {
            foreach (var avatarId in GameSystem.GetTeamMembers(team).ToList())
            {
                if (
                    GameSystem.GetTeamType(avatarId) != WiredTeamType.Freeze
                    || !AvatarModule.TryGetAvatar(avatarId, out var avatar)
                )
                    continue;

                var player = new FreezePlayer
                {
                    Team = team,
                    Lives = RoomConfig.FreezeStartingLives,
                    Snowballs = RoomConfig.FreezeStartingSnowballs,
                };

                _players[avatarId] = player;

                SendLives(avatar, player);
            }
        }

        _teamsAtStart = _players.Values.Select(x => x.Team).Distinct().Count();

        if (_players.Count == 0)
            return;

        // Whoever stands on the field without playing is sent off it.
        foreach (var avatar in AvatarModule.Avatars.ToList())
        {
            if (
                !_players.ContainsKey(avatar.ObjectId)
                && TileAt(avatar.X, avatar.Y) is not null
                && RandomExit() is { } exit
            )
                await AvatarModule.RelocateAvatarAsync(avatar, exit, ct);
        }
    }

    private async Task EndAsync(CancellationToken ct)
    {
        foreach (var (avatarId, player) in _players.ToList())
        {
            if (!AvatarModule.TryGetAvatar(avatarId, out var avatar))
                continue;

            avatar.SetFrozen(false);
            player.FrozenUntilMs = 0;
            player.ShieldUntilMs = 0;

            await DressAsync(avatar, player, ct);
        }

        await ClearAsync(ct);
    }

    /// <summary>Nothing lies on the field and nobody plays: the tiles are plain ice again.</summary>
    private async Task ClearAsync(CancellationToken ct)
    {
        TimerSystem.Cancel(AGENDA_TIMER_KEY);

        foreach (
            var tileId in _snowballs.Select(x => x.TileId).Concat(_blastedUntilMs.Keys).ToList()
        )
            await ResetTileAsync(tileId);

        _snowballs.Clear();
        _blastedUntilMs.Clear();
        _players.Clear();
        _teamsAtStart = 0;
    }

    private Task ForgetAsync(RoomObjectId avatarId, CancellationToken ct) =>
        _players.Remove(avatarId) ? EndIfDecidedAsync(ct) : Task.CompletedTask;

    private void ScheduleAgenda()
    {
        long? next = null;

        void Consider(long dueAtMs)
        {
            if (dueAtMs > 0 && (next is null || dueAtMs < next))
                next = dueAtMs;
        }

        foreach (var snowball in _snowballs)
            Consider(snowball.DueAtMs);

        foreach (var until in _blastedUntilMs.Values)
            Consider(until);

        foreach (var player in _players.Values)
        {
            Consider(player.FrozenUntilMs);
            Consider(player.ShieldUntilMs);
        }

        if (next is { } dueAtMs)
            TimerSystem.ScheduleAt(AGENDA_TIMER_KEY, dueAtMs, OnAgendaAsync);
        else
            TimerSystem.Cancel(AGENDA_TIMER_KEY);
    }

    private async Task OnAgendaAsync(CancellationToken ct)
    {
        // Held by its counter, the game waits: what was due happens when it goes on.
        if (GameSystem.IsGamePaused)
        {
            TimerSystem.Schedule(AGENDA_TIMER_KEY, HELD_RETRY_MS, OnAgendaAsync);

            return;
        }

        var now = NowMs();

        foreach (var (tileId, _) in _blastedUntilMs.Where(x => x.Value <= now).ToList())
        {
            _blastedUntilMs.Remove(tileId);

            await ResetTileAsync(tileId);
        }

        foreach (var (avatarId, player) in _players.ToList())
        {
            if (!AvatarModule.TryGetAvatar(avatarId, out var avatar))
                continue;

            if (player.FrozenUntilMs > 0 && player.FrozenUntilMs <= now)
            {
                // A thawed player is shielded for a while (Arcturus's unfreeze).
                player.FrozenUntilMs = 0;
                avatar.SetFrozen(false);

                await ShieldAsync(avatar, player, ct);
            }
            else if (player.ShieldUntilMs > 0 && player.ShieldUntilMs <= now)
            {
                player.ShieldUntilMs = 0;

                await DressAsync(avatar, player, ct);
            }
        }

        foreach (var snowball in _snowballs.Where(x => x.DueAtMs <= now).ToList())
        {
            _snowballs.Remove(snowball);

            await BlastAsync(snowball, ct);
        }

        if (GameSystem.IsGameRunning)
            ScheduleAgenda();
    }

    private async Task BlastAsync(Snowball snowball, CancellationToken ct)
    {
        if (
            !FurniModule.TryGetFloorItem(snowball.TileId, out var item)
            || item.Logic is not FurnitureFreezeTileLogic origin
        )
            return;

        // The snowball is the thrower's to throw again.
        if (_players.TryGetValue(snowball.ThrowerId, out var thrower))
            thrower.Snowballs = Math.Min(RoomConfig.FreezeMaxSnowballs, thrower.Snowballs + 1);

        List<(FurnitureFreezeTileLogic Tile, int Distance)> reached = [(origin, 0)];

        await BreakBlockAsync(origin.X, origin.Y, 0, snowball, ct);

        foreach (
            var direction in (snowball.Straight ? STRAIGHT : []).Concat(
                snowball.Diagonal ? DIAGONAL : []
            )
        )
        {
            for (var distance = 1; distance <= snowball.Reach; distance++)
            {
                var (x, y) = (origin.X + direction.X * distance, origin.Y + direction.Y * distance);

                // The blast runs along the field and no further, and a whole block stops it.
                if (TileAt(x, y) is not { } tile)
                    break;

                reached.Add((tile, distance));

                if (await BreakBlockAsync(x, y, distance, snowball, ct))
                    break;
            }
        }

        var until = NowMs() + RoomConfig.FreezeBlastShownMs;

        foreach (var (tile, distance) in reached)
        {
            _blastedUntilMs[tile.ObjectId] = until;

            await tile.SetStateAsync(BLAST_STATE + distance * RoomConfig.FreezeBlastStepMs);
        }

        foreach (var (tile, _) in reached)
        {
            foreach (
                var avatar in AvatarModule
                    .GetAvatarsOnTile(MapModule.ToIdx(tile.X, tile.Y))
                    .ToList()
            )
                await HitAsync(avatar, snowball, ct);
        }

        await EndIfDecidedAsync(ct);
    }

    /// <summary>Breaks the whole block on a tile; false when there was none.</summary>
    private async Task<bool> BreakBlockAsync(
        int x,
        int y,
        int distance,
        Snowball snowball,
        CancellationToken ct
    )
    {
        var block = FurniModule
            .GetFloorItemsOnTile(MapModule.ToIdx(x, y))
            .Select(item => item.Logic)
            .OfType<FurnitureFreezeBlockLogic>()
            .FirstOrDefault(block => block.IsWhole);

        if (block is null)
            return false;

        var powerUp =
            _random.Next(100) < RoomConfig.FreezePowerUpChancePercent
                ? (FreezePowerUpType)
                    _random.Next((int)FreezePowerUpType.Range, (int)FreezePowerUpType.Shield + 1)
                : FreezePowerUpType.None;

        await block.BreakAsync(powerUp, distance * RoomConfig.FreezeBlastStepMs);

        if (_players.TryGetValue(snowball.ThrowerId, out var thrower))
            await GameSystem.GiveScoreAsync(
                thrower.Team,
                RoomConfig.FreezeBlockPoints,
                block.ObjectId,
                snowball.ThrowerId,
                0,
                ct
            );

        return true;
    }

    private async Task HitAsync(IRoomAvatar avatar, Snowball snowball, CancellationToken ct)
    {
        if (
            !_players.TryGetValue(avatar.ObjectId, out var player)
            || player.FrozenUntilMs > 0
            || player.ShieldUntilMs > 0
        )
            return;

        if (_players.TryGetValue(snowball.ThrowerId, out var thrower))
        {
            var enemy = thrower.Team != player.Team;

            await GameSystem.GiveScoreAsync(
                thrower.Team,
                enemy ? RoomConfig.FreezeHitPoints : RoomConfig.FreezeFriendlyHitPoints,
                snowball.TileId,
                snowball.ThrowerId,
                0,
                ct
            );

            // "For freezing %limit% Habbos in Freeze" (badge_desc_ACH_EsA1). Inference: an
            // enemy, since a teammate could be frozen for it at will.
            if (
                enemy
                && AvatarModule.TryGetAvatar(snowball.ThrowerId, out var by)
                && by is IRoomPlayer freezer
            )
                GameSystem.RecordFacts(
                    (freezer.PlayerId, AchievementSources.ROOM_GAME_ACTION, FROZE_A_HABBO, 1)
                );
        }

        player.Lives--;

        SendLives(avatar, player);

        if (player.Lives <= 0)
        {
            await PutOutAsync(avatar, ct);

            return;
        }

        player.FrozenUntilMs = NowMs() + RoomConfig.FreezeFrozenMs;
        player.Snowballs = Math.Max(
            Math.Min(player.Snowballs, RoomConfig.FreezeStartingSnowballs),
            player.Snowballs - RoomConfig.FreezeSnowballsLostOnHit
        );
        player.ExtraRange = Math.Max(0, player.ExtraRange - RoomConfig.FreezeRangeLostOnHit);

        await AvatarModule.StopWalkingAsync(avatar, ct);

        avatar.SetFrozen(true);

        await DressAsync(avatar, player, ct);
    }

    /// <summary>Out of lives: to an exit tile, and out of the team.</summary>
    private async Task PutOutAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        _players.Remove(avatar.ObjectId);

        if (RandomExit() is { } exit)
            await AvatarModule.RelocateAvatarAsync(avatar, exit, ct);

        await GameSystem.RetireFromTeamAsync(avatar.ObjectId, ct);
    }

    /// <summary>
    /// The game is over once nobody plays Freeze any more, or one team is left of several. A
    /// game other teams still play (Banzai, on the same game) goes on, unless every Banzai tile is
    /// locked and they have nothing left to play for.
    /// </summary>
    private async Task EndIfDecidedAsync(CancellationToken ct)
    {
        if (!GameSystem.IsGameRunning || _teamsAtStart == 0 || IsUndecided)
            return;

        if (!GameSystem.IsBanzaiFieldLocked() && OthersPlay())
            return;

        await GameSystem.EndGameAsync(ct);
    }

    /// <summary>Whether a team has a member who plays something other than Freeze.</summary>
    private bool OthersPlay()
    {
        for (var team = GameTeamType.Red; team <= GameTeamType.Yellow; team++)
        {
            if (
                GameSystem
                    .GetTeamMembers(team)
                    .Any(id => GameSystem.GetTeamType(id) != WiredTeamType.Freeze)
            )
                return true;
        }

        return false;
    }

    private async Task ShieldAsync(IRoomAvatar avatar, FreezePlayer player, CancellationToken ct)
    {
        var now = NowMs();

        if (player.ShieldUntilMs <= 0)
            player.ShieldUntilMs = now + RoomConfig.FreezeShieldMs;
        else if (RoomConfig.FreezeShieldStacks)
            player.ShieldUntilMs += RoomConfig.FreezeShieldMs;

        await DressAsync(avatar, player, ct);

        ScheduleAgenda();
    }

    /// <summary>The effect of what the player is now: frozen, shielded, or their team's.</summary>
    private Task DressAsync(IRoomAvatar avatar, FreezePlayer player, CancellationToken ct)
    {
        var effectId =
            player.FrozenUntilMs > 0 ? RoomConfig.FreezeFrozenEffectId
            : player.ShieldUntilMs > 0 ? EffectOf(RoomConfig.FreezeShieldEffectIds, player.Team)
            : EffectOf(RoomConfig.FreezeTeamEffectIds, player.Team);

        return avatar.EffectId == effectId
            ? Task.CompletedTask
            : AvatarModule.SetAvatarEffectAsync(avatar.ObjectId, effectId, ct);
    }

    private static int EffectOf(int[] effectIds, GameTeamType team) =>
        (int)team < effectIds.Length ? effectIds[(int)team] : NO_EFFECT;

    /// <summary>
    /// The player's lives, for the gauge the client draws on their avatar
    /// (<c>RoomMessageHandler.onGamePlayerNumberValue</c>, by room index).
    /// </summary>
    private void SendLives(IRoomAvatar avatar, FreezePlayer player) =>
        _roomGrain.SendComposerToRoomAndForget(
            new GamePlayerValueMessageComposer
            {
                UserId = avatar.ObjectId.Value,
                Value = Math.Max(0, player.Lives),
            }
        );

    private async Task ResetTileAsync(RoomObjectId tileId)
    {
        if (
            FurniModule.TryGetFloorItem(tileId, out var item)
            && item.Logic is FurnitureFreezeTileLogic tile
            && tile.GetState() != 0
        )
            await tile.SetStateAsync(0);
    }

    private FurnitureFreezeTileLogic? TileAt(int x, int y) =>
        MapModule.InBounds(x, y)
            ? FurniModule
                .GetFloorItemsOnTile(MapModule.ToIdx(x, y))
                .Select(item => item.Logic)
                .OfType<FurnitureFreezeTileLogic>()
                .FirstOrDefault()
            : null;

    private int? RandomExit()
    {
        var exits = FurniModule
            .Items.Where(item => item.Logic is FurnitureFreezeExitLogic)
            .OfType<Turbo.Primitives.Rooms.Object.Furniture.Floor.IRoomFloorItem>()
            .ToList();

        if (exits.Count == 0)
            return null;

        var exit = exits[_random.Next(exits.Count)];

        return MapModule.ToIdx(exit.X, exit.Y);
    }
}
