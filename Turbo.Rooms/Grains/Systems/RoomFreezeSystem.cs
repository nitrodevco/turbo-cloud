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
/// are the game's, and what is Freeze's own is here. The rules are Habbo's as one player showed
/// them (official client capture 2026-12-24, qlab-ctx31 to qlab-ctx42), and every number is an
/// option of <c>RoomConfig</c>:
/// <list type="bullet">
/// <item>A player starts with a snowball, and with lives in a room with an Exit Tile. They throw
/// by using a Freeze tile they stand on or beside; the snowball lies from the next beat, and
/// blasts two seconds after it, a tile further along the field every tenth of a second.</item>
/// <item>A player the blast reaches loses a life and its points, stands frozen for five seconds
/// and is shielded for five more. Out of lives, they go to an exit once thawed, and out of their
/// team.</item>
/// <item>A whole ice block stops the blast and breaks, sometimes leaving a power-up. A snowball
/// it reaches blasts at once.</item>
/// <item>A held game takes no throw, and nothing else waits for it: a snowball lands and blasts,
/// a player thaws and a shield ends as if it ran (qlab-ctx41 m2, qlab-ctx42 m1 to m4).</item>
/// </list>
/// Inferences, from having had one player: the thrower's team gains points for an enemy, and the
/// game ends once one team is left of several.
/// </summary>
public sealed class RoomFreezeSystem(RoomGrain roomGrain)
    : RoomGrainComponent(roomGrain),
        IRoomEventListener
{
    private const int NO_EFFECT = 0;

    /// <summary>The state of a tile a snowball blasted: 11000 and the delay it is drawn with.</summary>
    private const int BLAST_STATE = 11000;

    /// <summary>
    /// The state of a tile a snowball lies on: a thousand, and another for every second range
    /// power-up of its thrower up to four, or six for a mega snowball (official client capture
    /// 2026-12-24, qlab-ctx40: 1000 with one, 2000 with two and three, 3000 with four and five,
    /// 4000 with six to eight).
    /// </summary>
    private const int SNOWBALL_STATE = 1000;
    private const int LARGEST_SNOWBALL = 4;
    private const int MEGA_SNOWBALL = 6;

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

    /// <summary>
    /// A thrown snowball: it lies on the tile from <paramref name="LandsAtMs"/> and blasts at
    /// <paramref name="BlastsAtMs"/>.
    /// </summary>
    private sealed record Snowball(
        long LandsAtMs,
        long BlastsAtMs,
        RoomObjectId ThrowerId,
        RoomObjectId TileId,
        int Size,
        int Reach,
        bool Diagonal,
        bool Straight
    )
    {
        public bool HasLanded { get; set; }

        public long DueAtMs => HasLanded ? BlastsAtMs : LandsAtMs;
    }

    /// <summary>
    /// One arm of a blast on its way, at the tile it reaches at <paramref name="ArrivesAtMs"/> and
    /// with <paramref name="Left"/> more to go.
    /// </summary>
    private sealed record Front(
        long ArrivesAtMs,
        int X,
        int Y,
        (int X, int Y) Direction,
        int Left,
        RoomObjectId ThrowerId
    );

    private readonly Dictionary<RoomObjectId, FreezePlayer> _players = [];
    private readonly List<Snowball> _snowballs = [];

    /// <summary>The blasts under way, by when each gets to its next tile.</summary>
    private readonly PriorityQueue<Front, long> _fronts = new();
    private readonly Random _random = Random.Shared;
    private int _teamsAtStart;

    /// <summary>
    /// Whether the game is played for lives, which takes an Exit Tile as it starts. Without one a
    /// hit freezes and shields a player and no more: they have no lives, the start and the hits no
    /// points, and no block leaves a life (official client capture 2026-12-24, qlab-ctx38: five
    /// hits in a game, 40 blocks).
    /// </summary>
    private bool _hasLives;

    public async Task OnRoomEventAsync(RoomEvent evt, CancellationToken ct)
    {
        switch (evt)
        {
            case GameEndedEvent:
                await EndAsync(ct);
                break;
            case GameTeamChangedEvent changed:
                await ForgetAsync(changed.AvatarId, ct);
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
    /// A player used a Freeze tile: they throw a snowball onto it when they play, are not frozen by
    /// one, have one to throw, stand on it or beside it, and none lies on it already. Where a
    /// blast was makes no difference, nor being off the field or frozen by wired (official client
    /// capture 2026-12-24, qlab-ctx37 h1, h6 and h10). It lies there from the room's next beat
    /// (<see cref="RoomGameSystem.NextBeatMs"/>) and blasts exactly <c>FreezeFuseMs</c> after it.
    /// </summary>
    public bool Throw(RoomObjectId avatarId, FurnitureFreezeTileLogic tile)
    {
        if (
            !GameSystem.IsGameInPlay
            || !_players.TryGetValue(avatarId, out var player)
            || player.FrozenUntilMs > 0
            || player.Snowballs <= 0
            || _snowballs.Any(x => x.TileId == tile.ObjectId)
            || !AvatarModule.TryGetAvatar(avatarId, out var avatar)
            || Math.Max(Math.Abs(avatar.X - tile.X), Math.Abs(avatar.Y - tile.Y)) > 1
        )
            return false;

        var mega = player.NextMega;
        var landsAtMs = GameSystem.NextBeatMs();

        _snowballs.Add(
            new Snowball(
                landsAtMs,
                landsAtMs + RoomConfig.FreezeFuseMs,
                avatarId,
                tile.ObjectId,
                mega ? MEGA_SNOWBALL : Math.Min(LARGEST_SNOWBALL, 1 + player.ExtraRange / 2),
                mega ? RoomConfig.FreezeMegaRange : RoomConfig.FreezeRange + player.ExtraRange,
                Diagonal: mega || player.NextDiagonal,
                Straight: mega || !player.NextDiagonal
            )
        );

        player.Snowballs--;
        player.NextMega = false;
        player.NextDiagonal = false;

        ScheduleAgenda();

        return true;
    }

    /// <summary>
    /// A player stepped onto a broken block and took what lay on it. No points come with it, nor
    /// with breaking a block (official client capture 2026-12-24, qlab-ctx37 h1 to h3), and a life
    /// past the most a player holds is taken for nothing (qlab-ctx34 g5: 6100 became 16000 at
    /// three lives).
    /// </summary>
    public async Task TakePowerUpAsync(
        RoomObjectId avatarId,
        FreezePowerUpType powerUp,
        CancellationToken ct
    )
    {
        if (
            !_players.TryGetValue(avatarId, out var player)
            || !AvatarModule.TryGetAvatar(avatarId, out var avatar)
        )
            return;

        switch (powerUp)
        {
            case FreezePowerUpType.Range:
                player.ExtraRange++;
                break;
            case FreezePowerUpType.Snowball:
                player.Snowballs++;
                break;
            case FreezePowerUpType.Diagonal:
                player.NextDiagonal = true;
                break;
            case FreezePowerUpType.Mega:
                player.NextMega = true;
                break;
            case FreezePowerUpType.Life:
                if (!_hasLives || player.Lives >= RoomConfig.FreezeMaxLives)
                    break;

                player.Lives++;
                SendLives(avatar, player);
                await ScoreAsync(player.Team, RoomConfig.FreezeLifePoints, avatarId, avatarId, ct);
                break;
            case FreezePowerUpType.Shield:
                await ShieldAsync(avatar, player, RoomConfig.FreezeShieldMs, ct);
                break;
        }

        // "For collecting %limit% Freeze power-ups" (badge_desc_ACH_FreezePowerUp).
        if (avatar is IRoomPlayer taker)
            GameSystem.RecordFacts(
                (taker.PlayerId, AchievementSources.ROOM_GAME_ACTION, POWER_UP_TAKEN, 1)
            );
    }

    /// <summary>
    /// Sets the players up as a game starts. Who stands on the field with a Freeze team plays; who
    /// has one and stands anywhere else is out of it, also in a room without a field. A player on
    /// the field in no team is teleported to an exit; one in a wired or a Banzai team stays, and
    /// does not play. Everyone on the field in a team, whatever its kind, brings it
    /// <c>FreezeStartingPoints</c> in a game with lives (official client capture 2026-12-24,
    /// qlab-ctx31 f6 and f23, ctx33 d10, ctx34 g17 to g21, ctx37 h1). Pets stay too (2/2, ctx37).
    /// <para>
    /// <see cref="RoomGameSystem"/> calls it before the game runs and before anyone hears of it:
    /// Habbo's Banzai sphere showed red leading a game that did not run yet, and then the start
    /// (2026-12-25, qlab-ctx46 q1).
    /// </para>
    /// </summary>
    internal async Task StartAsync(CancellationToken ct)
    {
        Clear();

        _hasLives = !FurniModule.LogicsOf<FurnitureFreezeExitLogic>().IsEmpty;

        var bystanders = new List<IRoomAvatar>();
        var scorers = new List<(RoomObjectId AvatarId, GameTeamType Team)>();

        foreach (var avatar in AvatarModule.Avatars.ToList())
        {
            var team = GameSystem.GetTeam(avatar.ObjectId);
            var plays =
                team != GameTeamType.None
                && GameSystem.GetTeamType(avatar.ObjectId) == WiredTeamType.Freeze;

            if (TileAt(avatar.X, avatar.Y) is null)
            {
                if (plays)
                    await GameSystem.LeaveTeamAsync(avatar.ObjectId, ct);

                continue;
            }

            if (team == GameTeamType.None)
            {
                if (avatar is IRoomPlayer)
                    bystanders.Add(avatar);

                continue;
            }

            scorers.Add((avatar.ObjectId, team));

            if (!plays)
                continue;

            var player = new FreezePlayer
            {
                Team = team,
                Lives = _hasLives ? RoomConfig.FreezeStartingLives : 0,
                Snowballs = RoomConfig.FreezeStartingSnowballs,
            };

            _players[avatar.ObjectId] = player;

            SendLives(avatar, player);
        }

        _teamsAtStart = _players.Values.Select(x => x.Team).Distinct().Count();

        if (_hasLives)
            foreach (var (avatarId, team) in scorers)
                await GameSystem.AddPointsAsync(
                    team,
                    RoomConfig.FreezeStartingPoints,
                    avatarId,
                    ct
                );

        foreach (var avatar in bystanders)
            await SendToExitAsync(avatar, ct);
    }

    private async Task EndAsync(CancellationToken ct)
    {
        foreach (var (avatarId, player) in _players.ToList())
        {
            if (!AvatarModule.TryGetAvatar(avatarId, out var avatar))
                continue;

            player.FrozenUntilMs = 0;
            player.ShieldUntilMs = 0;

            await DressAsync(avatar, player, ct);
        }

        Clear();
    }

    private void Clear()
    {
        TimerSystem.Cancel(AGENDA_TIMER_KEY);

        _snowballs.Clear();
        _fronts.Clear();
        _players.Clear();
        _teamsAtStart = 0;
    }

    /// <summary>
    /// A player is out of the game: out of lives, out of their team or gone from the room. What
    /// was left of their lives is taken from the team's score, ten points for each and ten for the
    /// player: one who left with two lives took 30 (official client capture 2026-12-24,
    /// qlab-ctx37 h12), one out of lives the last 10 (qlab-ctx34 g17).
    /// </summary>
    private async Task ForgetAsync(RoomObjectId avatarId, CancellationToken ct)
    {
        if (!_players.Remove(avatarId, out var player))
            return;

        // Frozen or shielded still, they are not any more.
        if (AvatarModule.TryGetAvatar(avatarId, out var avatar))
        {
            player.FrozenUntilMs = 0;
            player.ShieldUntilMs = 0;

            await DressAsync(avatar, player, ct);
        }

        if (_hasLives)
            await ScoreAsync(
                player.Team,
                -(player.Lives + 1) * RoomConfig.FreezeLifePoints,
                avatarId,
                default,
                ct
            );

        await EndIfDecidedAsync(ct);
    }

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

        if (_fronts.Count > 0)
            Consider(GameSystem.NextBeatMs());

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
        var now = GameSystem.BeatMs();

        foreach (var (avatarId, player) in _players.ToList())
        {
            // One who went out before may have ended the game for the rest.
            if (!IsPlaying(avatarId) || !AvatarModule.TryGetAvatar(avatarId, out var avatar))
                continue;

            if (player.FrozenUntilMs > 0 && player.FrozenUntilMs <= now)
            {
                player.FrozenUntilMs = 0;

                if (_hasLives && player.Lives <= 0)
                    await PutOutAsync(avatar, ct);
                else
                    await ShieldAsync(avatar, player, RoomConfig.FreezeThawShieldMs, ct);
            }
            else if (player.ShieldUntilMs > 0 && player.ShieldUntilMs <= now)
            {
                player.ShieldUntilMs = 0;

                await DressAsync(avatar, player, ct);
            }
        }

        foreach (var snowball in _snowballs.Where(x => x.DueAtMs <= now).ToList())
        {
            if (snowball.HasLanded)
            {
                // Its own tile is drawn with its first ring.
                if (TileOf(snowball.TileId) is { } tile)
                    Send(
                        new Front(
                            now + RoomConfig.FreezeBlastStepMs,
                            tile.X,
                            tile.Y,
                            default,
                            0,
                            snowball.ThrowerId
                        )
                    );

                SetOff(snowball, now);
            }
            else
                await LandAsync(snowball);
        }

        await BlastAsync(now, ct);

        // What the game itself did on the beat goes out on it.
        await GameSystem.SendGameFurniAsync(ct);

        if (GameSystem.IsGameRunning)
            ScheduleAgenda();
    }

    private async Task LandAsync(Snowball snowball)
    {
        snowball.HasLanded = true;

        if (TileOf(snowball.TileId) is { } tile)
            await tile.ShowAsync(snowball.Size * SNOWBALL_STATE);
    }

    /// <summary>
    /// A snowball blasts at <paramref name="atMs"/>: every arm of it is a step on its way, and the
    /// snowball the thrower's to throw again.
    /// </summary>
    private void SetOff(Snowball snowball, long atMs)
    {
        _snowballs.Remove(snowball);

        if (_players.TryGetValue(snowball.ThrowerId, out var thrower))
            thrower.Snowballs++;

        if (TileOf(snowball.TileId) is not { } tile)
            return;

        foreach (
            var direction in (snowball.Straight ? STRAIGHT : []).Concat(
                snowball.Diagonal ? DIAGONAL : []
            )
        )
            Send(
                new Front(
                    atMs + RoomConfig.FreezeBlastStepMs,
                    tile.X + direction.X,
                    tile.Y + direction.Y,
                    direction,
                    snowball.Reach - 1,
                    snowball.ThrowerId
                )
            );
    }

    private void Send(Front front) => _fronts.Enqueue(front, front.ArrivesAtMs);

    /// <summary>
    /// The blasts go on until the next beat: a tile further for every <c>FreezeBlastStepMs</c>,
    /// along the field and no further, up to and with a whole block, and each snowball they get to
    /// blasts from there. A tile shows the first to reach it on the beat, with the milliseconds it
    /// takes from there (official client capture 2026-12-24, qlab-ctx39 p1: two tiles from one
    /// that blasted, at 11200, another did at once instead of half a second later, 11300 around it
    /// and 11500 three tiles off; the sixth tile showed 11100 on the next beat).
    /// </summary>
    private async Task BlastAsync(long beatMs, CancellationToken ct)
    {
        var nextBeatMs = GameSystem.NextBeatMs();
        var shown = new HashSet<RoomObjectId>();

        while (_fronts.TryPeek(out var front, out _) && front.ArrivesAtMs <= nextBeatMs)
        {
            _fronts.Dequeue();

            if (TileAt(front.X, front.Y) is not { } tile)
                continue;

            var delayMs = (int)(front.ArrivesAtMs - beatMs);

            if (shown.Add(tile.ObjectId))
                await tile.ShowAsync(BLAST_STATE + delayMs);

            if (_snowballs.Find(x => x.HasLanded && x.TileId == tile.ObjectId) is { } snowball)
                SetOff(snowball, front.ArrivesAtMs);

            foreach (
                var avatar in AvatarModule
                    .GetAvatarsOnTile(MapModule.ToIdx(front.X, front.Y))
                    .ToList()
            )
                await HitAsync(avatar, front.ThrowerId, tile.ObjectId, beatMs, ct);

            if (await BreakBlockAsync(front.X, front.Y, delayMs) || front.Left <= 0)
                continue;

            Send(
                front with
                {
                    ArrivesAtMs = front.ArrivesAtMs + RoomConfig.FreezeBlastStepMs,
                    X = front.X + front.Direction.X,
                    Y = front.Y + front.Direction.Y,
                    Left = front.Left - 1,
                }
            );
        }
    }

    /// <summary>Breaks the whole block on a tile; false when there was none.</summary>
    private async Task<bool> BreakBlockAsync(int x, int y, int delayMs)
    {
        var block = FurniModule
            .GetFloorItemsOnTile(MapModule.ToIdx(x, y))
            .Select(item => item.Logic)
            .OfType<FurnitureFreezeBlockLogic>()
            .FirstOrDefault(block => block.IsWhole);

        if (block is null)
            return false;

        await block.BreakAsync(PickPowerUp(), delayMs);

        return true;
    }

    /// <summary>
    /// What a block leaves as it breaks, by <c>FreezePowerUpWeights</c>; no life in a game without
    /// them.
    /// </summary>
    private FreezePowerUpType PickPowerUp()
    {
        var weights = RoomConfig
            .FreezePowerUpWeights.Select(
                (weight, i) =>
                    !_hasLives && FreezePowerUpType.None + i == FreezePowerUpType.Life ? 0 : weight
            )
            .ToArray();
        var picked = _random.Next(Math.Max(1, weights.Sum()));

        for (var i = 0; i < weights.Length; i++)
        {
            picked -= weights[i];

            if (picked < 0)
                return FreezePowerUpType.None + i;
        }

        return FreezePowerUpType.None;
    }

    /// <summary>
    /// A blast reached a player: they lose a life, which costs their team its ten points, and
    /// stand frozen; also with their last life, and only then are they out (official client capture
    /// 2026-12-24, qlab-ctx34 g17: 40, 30, 20 and 10 with the hits, 0 as they went). Neither
    /// <c>@is_frozen</c> nor Unfreeze User knows of it: the box did not thaw them (qlab-ctx37 h5).
    /// </summary>
    private async Task HitAsync(
        IRoomAvatar avatar,
        RoomObjectId throwerId,
        RoomObjectId tileId,
        long beatMs,
        CancellationToken ct
    )
    {
        if (
            !_players.TryGetValue(avatar.ObjectId, out var player)
            || player.FrozenUntilMs > 0
            || player.ShieldUntilMs > 0
        )
            return;

        if (_hasLives)
        {
            player.Lives--;

            SendLives(avatar, player);

            await ScoreAsync(player.Team, -RoomConfig.FreezeLifePoints, tileId, default, ct);
        }

        if (_players.TryGetValue(throwerId, out var thrower) && thrower.Team != player.Team)
        {
            await ScoreAsync(thrower.Team, RoomConfig.FreezeHitPoints, tileId, throwerId, ct);

            // "For freezing %limit% Habbos in Freeze" (badge_desc_ACH_EsA1). Inference: an
            // enemy, since a teammate could be frozen for it at will.
            if (AvatarModule.TryGetAvatar(throwerId, out var by) && by is IRoomPlayer freezer)
                GameSystem.RecordFacts(
                    (freezer.PlayerId, AchievementSources.ROOM_GAME_ACTION, FROZE_A_HABBO, 1)
                );
        }

        // Their snowballs and their range they keep (qlab-ctx39 p1, two hits).
        player.FrozenUntilMs = beatMs + RoomConfig.FreezeFrozenMs;

        await AvatarModule.StopWalkingAsync(avatar, ct);

        await DressAsync(avatar, player, ct);
    }

    /// <summary>
    /// Out of lives: teleported to an exit, straight from the effect of the frozen, and out of the
    /// team and so of the game (official client capture 2026-12-24, qlab-ctx39 p1).
    /// </summary>
    private async Task PutOutAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        await SendToExitAsync(avatar, ct);

        await GameSystem.RetireFromTeamAsync(avatar.ObjectId, ct);
    }

    private Task SendToExitAsync(IRoomAvatar avatar, CancellationToken ct) =>
        RandomExit() is { } exit
            ? AvatarModule.TeleportAvatarAsync(avatar, exit, fast: false, ct)
            : Task.CompletedTask;

    private Task ScoreAsync(
        GameTeamType team,
        int points,
        RoomObjectId sourceId,
        RoomObjectId scorerId,
        CancellationToken ct
    ) => GameSystem.GiveScoreAsync(team, points, sourceId, scorerId, 0, ct);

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

    private async Task ShieldAsync(
        IRoomAvatar avatar,
        FreezePlayer player,
        int shieldMs,
        CancellationToken ct
    )
    {
        player.ShieldUntilMs = Math.Max(player.ShieldUntilMs, GameSystem.BeatMs() + shieldMs);

        await DressAsync(avatar, player, ct);

        ScheduleAgenda();
    }

    /// <summary>
    /// The effect of what the player is now, frozen or shielded, over their team's, which they
    /// keep.
    /// </summary>
    private Task DressAsync(IRoomAvatar avatar, FreezePlayer player, CancellationToken ct)
    {
        var effectId =
            player.FrozenUntilMs > 0 ? RoomConfig.FreezeFrozenEffectId
            : player.ShieldUntilMs > 0 ? EffectOf(RoomConfig.FreezeShieldEffectIds, player.Team)
            : NO_EFFECT;

        if (effectId > 0)
            return AvatarModule.SetAvatarEffectAsync(
                avatar.ObjectId,
                effectId,
                AvatarEffectSource.Freeze,
                ct
            );

        // A teleport's effect, or wired's Freeze, ends by itself.
        return IsGameEffect(avatar.EffectId, player.Team)
            ? AvatarModule.PutKeptEffectBackAsync(avatar, ct)
            : Task.CompletedTask;
    }

    private bool IsGameEffect(int effectId, GameTeamType team) =>
        effectId > 0
        && (
            effectId == RoomConfig.FreezeFrozenEffectId
            || effectId == EffectOf(RoomConfig.FreezeShieldEffectIds, team)
        );

    private static int EffectOf(int[] effectIds, GameTeamType team) =>
        (int)team < effectIds.Length ? effectIds[(int)team] : NO_EFFECT;

    /// <summary>
    /// The player's lives, for the gauge the client draws on their avatar
    /// (<c>RoomMessageHandler.onGamePlayerNumberValue</c>, by room index).
    /// </summary>
    private void SendLives(IRoomAvatar avatar, FreezePlayer player)
    {
        if (_hasLives)
            _roomGrain.SendComposerToRoomAndForget(
                new GamePlayerValueMessageComposer
                {
                    UserId = avatar.ObjectId.Value,
                    Value = player.Lives,
                }
            );
    }

    private FurnitureFreezeTileLogic? TileOf(RoomObjectId tileId) =>
        FurniModule.TryGetFloorItem(tileId, out var item)
            ? item.Logic as FurnitureFreezeTileLogic
            : null;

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
        var exits = FurniModule.LogicsOf<FurnitureFreezeExitLogic>();

        if (exits.IsEmpty)
            return null;

        var exit = exits[_random.Next(exits.Length)].Context.RoomObject;

        return MapModule.ToIdx(exit.X, exit.Y);
    }
}
