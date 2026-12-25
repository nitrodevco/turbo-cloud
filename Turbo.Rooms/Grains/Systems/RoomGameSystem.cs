using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Messages.Outgoing.Room.Session;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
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
using Turbo.Rooms.Object.Logic.Furniture.Floor.Highscore;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// The room's game: who is on which team, the team scores, and whether a game is running.
/// Joining a team wears the team effect, scores reset when a game starts, and the start, the end
/// and every score change are published as room events.
///
/// A team is kept by avatar, not by player: a bot joins a team and scores like a player (Join Team
/// on the bot Frank put the red team effect on it, and its Give Score fired Score Achieved;
/// official client capture 2026-10-25, wired matrix action.9.B3, trigger.10.R2).
///
/// It knows nothing of who drives it. A game counter furni starts and ends the game, wired boxes
/// move players between teams and hand out points, and wired triggers listen for the events;
/// game furni (<see cref="IRoomGameFurni"/>: the team gates, scoreboards and Banzai tiles, and
/// Freeze's and Football's on the same teams) is told each change and shows it.
/// </summary>
public sealed partial class RoomGameSystem(RoomGrain roomGrain)
    : RoomGrainComponent(roomGrain),
        IRoomEventListener
{
    private const int NO_EFFECT = 0;

    private readonly Dictionary<RoomObjectId, GameTeamType> _teamByAvatarId = [];

    /// <summary>The team effect each avatar was put in, so leaving takes off that one.</summary>
    private readonly Dictionary<RoomObjectId, int> _teamEffectByAvatarId = [];

    /// <summary>The kind of team each avatar joined, which <c>@team.type</c> reports.</summary>
    private readonly Dictionary<RoomObjectId, WiredTeamType> _teamTypeByAvatarId = [];
    private readonly int[] _teamScores = new int[(int)GameTeamType.Yellow + 1];

    /// <summary>When each team's score last changed, in the order the changes came; 0 for never.</summary>
    private readonly long[] _teamScoredAt = new long[(int)GameTeamType.Yellow + 1];
    private long _scoreChanges;
    private readonly Dictionary<(RoomObjectId sourceId, RoomObjectId avatarId), int> _scoreGrants =
    [];

    /// <summary>The game furni that changed and wait to be sent.</summary>
    private readonly HashSet<RoomObjectId> _changedFurniIds = [];

    /// <summary>A game is on, held or not: the gates stay shut and the scores stand.</summary>
    public bool IsGameRunning { get; private set; }

    /// <summary>The counter that owns the running game holds it: nothing is played until it goes on.</summary>
    public bool IsGamePaused { get; private set; }

    /// <summary>A game is on and not held: a step colours a tile and a point counts.</summary>
    public bool IsGameInPlay => IsGameRunning && !IsGamePaused;

    /// <summary>
    /// The counter that started the running game last; none for a game no counter started (a
    /// plugin's). Only it holds the game and ends it (<c>docs/room-games.md</c>, checked on Habbo
    /// by hand 2026-12-11).
    /// </summary>
    private RoomObjectId? _ownerId;

    /// <summary>When the running game started, which the time highscore boards measure from.</summary>
    private DateTimeOffset _startedAt;

    /// <summary>When the running game was held; null while it is played.</summary>
    private DateTimeOffset? _pausedAt;

    /// <summary>How long the running game was held, which is not time played. Inference.</summary>
    private TimeSpan _pausedFor;

    public Task OnRoomEventAsync(RoomEvent evt, CancellationToken ct)
    {
        if (evt is PlayerLeftEvent left)
            return ForgetAvatarAsync(left.ObjectId, ct);

        if (evt is BotRemovedEvent removed)
            return ForgetAvatarAsync(removed.ObjectId, ct);

        return Task.CompletedTask;
    }

    public GameTeamType GetTeam(RoomObjectId avatarId) =>
        _teamByAvatarId.TryGetValue(avatarId, out var team) ? team : GameTeamType.None;

    /// <summary>The team of a player in the room; none for a player who is not here.</summary>
    public GameTeamType GetTeam(PlayerId playerId) =>
        AvatarModule.TryGetPlayer(playerId, out var player)
            ? GetTeam(player.ObjectId)
            : GameTeamType.None;

    public WiredTeamType GetTeamType(RoomObjectId avatarId) =>
        _teamTypeByAvatarId.TryGetValue(avatarId, out var type) ? type : WiredTeamType.Wired;

    public int GetScore(GameTeamType team) => IsTeam(team) ? _teamScores[(int)team] : 0;

    /// <summary>
    /// 1 for the leading team, 4 for the last. A tie is not shared: the team that reached the
    /// score first places higher (red at 30 before green reached 30: red 1st held, green 1st and
    /// red 2nd failed; official client capture 2026-10-24, condition.31.R5), and teams that never
    /// scored go by team number (red alone at 0 placed 1st, condition.31.R1; inference: the
    /// order is red, green, blue, yellow).
    /// </summary>
    public int GetPlacement(GameTeamType team)
    {
        if (!IsTeam(team))
            return (int)GameTeamType.Yellow;

        var better = 0;

        for (var i = (int)GameTeamType.Red; i <= (int)GameTeamType.Yellow; i++)
        {
            if (i != (int)team && PlacesAbove(i, (int)team))
                better++;
        }

        return better + 1;
    }

    /// <summary>The team placed first, or none while nobody has scored.</summary>
    public GameTeamType LeadingTeam
    {
        get
        {
            var leader = GameTeamType.Red;

            for (var team = GameTeamType.Green; team <= GameTeamType.Yellow; team++)
            {
                if (PlacesAbove((int)team, (int)leader))
                    leader = team;
            }

            return GetScore(leader) > 0 ? leader : GameTeamType.None;
        }
    }

    private bool PlacesAbove(int team, int other)
    {
        if (_teamScores[team] != _teamScores[other])
            return _teamScores[team] > _teamScores[other];

        if (_teamScoredAt[team] != _teamScoredAt[other])
            return _teamScoredAt[team] < _teamScoredAt[other];

        return team < other;
    }

    private void SetTeamScore(GameTeamType team, int score)
    {
        _teamScores[(int)team] = score;
        _teamScoredAt[(int)team] = ++_scoreChanges;
    }

    /// <summary>The avatars on a team: players and bots.</summary>
    public IEnumerable<RoomObjectId> GetTeamMembers(GameTeamType team) =>
        _teamByAvatarId.Where(x => x.Value == team).Select(x => x.Key);

    public Task<bool> JoinTeamAsync(PlayerId playerId, GameTeamType team, CancellationToken ct) =>
        JoinTeamAsync(playerId, team, WiredTeamType.Wired, ct);

    public Task<bool> JoinTeamAsync(
        PlayerId playerId,
        GameTeamType team,
        WiredTeamType teamType,
        CancellationToken ct
    ) =>
        AvatarModule.TryGetPlayer(playerId, out var player)
            ? JoinTeamAsync(player.ObjectId, team, teamType, ct)
            : Task.FromResult(false);

    /// <summary>
    /// Puts the avatar in <paramref name="team"/>, wearing the team effect of the kind of team
    /// (<see cref="WiredTeamType"/>): the colours are one set of teams, the game they look like is not.
    /// </summary>
    public async Task<bool> JoinTeamAsync(
        RoomObjectId avatarId,
        GameTeamType team,
        WiredTeamType teamType,
        CancellationToken ct
    )
    {
        if (!IsTeam(team))
            return false;

        if (!AvatarModule.TryGetAvatar(avatarId, out var avatar))
            return false;

        if (GetTeam(avatarId) == team)
            return true;

        _teamByAvatarId[avatarId] = team;
        _teamTypeByAvatarId[avatarId] = teamType;

        var effectId = GetTeamEffectId(team, teamType);

        _teamEffectByAvatarId[avatarId] = effectId;

        await AvatarModule.SetAvatarEffectAsync(avatarId, effectId, ct);
        await PublishTeamChangedAsync(avatar, team, ct);

        return true;
    }

    public Task<bool> LeaveTeamAsync(PlayerId playerId, CancellationToken ct)
    {
        if (AvatarModule.TryGetPlayer(playerId, out var player))
            return LeaveTeamAsync(player.ObjectId, ct);

        SendPlayingGame(playerId, false);

        return Task.FromResult(false);
    }

    public async Task<bool> LeaveTeamAsync(RoomObjectId avatarId, CancellationToken ct)
    {
        AvatarModule.TryGetAvatar(avatarId, out var avatar);

        // A player in no team is still told they are not playing, and nothing else: Leave Team on
        // a user in no team sent YouArePlayingGame false and no AvatarEffect (official client
        // capture 2026-10-24, wired matrix action.10.B1, 2/2).
        if (!_teamByAvatarId.Remove(avatarId, out var team))
        {
            if (avatar is IRoomPlayer player)
                SendPlayingGame(player.PlayerId, false);

            return false;
        }

        _teamTypeByAvatarId.Remove(avatarId);

        var effectId = _teamEffectByAvatarId.Remove(avatarId, out var worn)
            ? worn
            : GetTeamEffectId(team, WiredTeamType.Wired);

        if (avatar is null)
        {
            await UpdateGameFurniAsync(RoomGameChange.Teams, ct);

            return true;
        }

        // Only the team colour is taken off, from under a teleport's or a trap's effect too. One
        // the avatar put on since is theirs.
        if (avatar.EffectId == effectId)
            await AvatarModule.SetAvatarEffectAsync(avatarId, NO_EFFECT, ct);
        else if (avatar.KeptEffectId == effectId)
            avatar.ForgetKeptEffect();

        await PublishTeamChangedAsync(avatar, GameTeamType.None, ct);

        return true;
    }

    /// <summary>
    /// Puts a team's score at a number, rather than adding to it: what writing the
    /// <c>@team.score</c> variable does. It is not a grant, so the per-game limits a scoring
    /// box obeys do not apply.
    /// </summary>
    public async Task<bool> SetScoreAsync(GameTeamType team, int score, CancellationToken ct)
    {
        if (!IsTeam(team))
            return false;

        var previous = _teamScores[(int)team];
        var next = Math.Max(0, score);

        if (next == previous)
            return false;

        SetTeamScore(team, next);

        await _roomGrain.PublishRoomEventAsync(
            new GameScoreChangedEvent
            {
                RoomId = _roomGrain.RoomId,
                CausedBy = ActionContext.CreateForSystem(_roomGrain.RoomId),
                Team = team,
                Score = next,
                PreviousScore = previous,
            },
            ct
        );

        await UpdateGameFurniAsync(RoomGameChange.Score, ct);

        return true;
    }

    /// <summary>
    /// Adds points to a team while a game runs, from a game counter's or game timer's start to its
    /// end: on Habbo, Give Score to a team with no game started added nothing (official client
    /// capture 2026-10-24, action.6.B1).
    /// <paramref name="timesPerGame"/> caps how often one source (the
    /// furni handing out the points) may score for one avatar during a game; zero means
    /// unlimited. <paramref name="scorerId"/> is the avatar the points were given for, none for a
    /// team score.
    /// </summary>
    public async Task<bool> GiveScoreAsync(
        GameTeamType team,
        int points,
        RoomObjectId sourceId,
        RoomObjectId scorerId,
        int timesPerGame,
        CancellationToken ct
    )
    {
        if (!IsTeam(team))
            return false;

        if (!IsGameInPlay)
            return false;

        if (timesPerGame > 0)
        {
            var key = (sourceId, scorerId);

            _scoreGrants.TryGetValue(key, out var granted);

            if (granted >= timesPerGame)
                return false;

            _scoreGrants[key] = granted + 1;
        }

        await AddPointsAsync(team, points, scorerId, ct);

        return true;
    }

    /// <summary>Adds points to a team, whether or not a game runs.</summary>
    internal async Task AddPointsAsync(
        GameTeamType team,
        int points,
        RoomObjectId scorerId,
        CancellationToken ct
    )
    {
        var previous = _teamScores[(int)team];

        SetTeamScore(team, Math.Max(0, previous + points));

        await _roomGrain.PublishRoomEventAsync(
            new GameScoreChangedEvent
            {
                RoomId = _roomGrain.RoomId,
                CausedBy = ActionContext.CreateForSystem(_roomGrain.RoomId),
                Team = team,
                Score = _teamScores[(int)team],
                PreviousScore = previous,
                ScoredBy = scorerId,
            },
            ct
        );

        await UpdateGameFurniAsync(RoomGameChange.Score, ct);
    }

    /// <summary>
    /// Starts a game no counter owns (a plugin's arena): scores and per-game score limits reset,
    /// and <see cref="EndGameAsync(CancellationToken)"/> ends it.
    /// </summary>
    public Task StartGameAsync(CancellationToken ct) => StartGameAsync(null, ct);

    /// <summary>
    /// A counter starts a game and owns it from here. A game already running is not ended or
    /// scored: its scores and its field go back to the start and it goes on under this counter,
    /// while the counter that owned it counts on for nothing. Inference: Game Starts fires for it
    /// as for any start.
    /// </summary>
    public Task StartGameAsync(RoomObjectId clockId, CancellationToken ct) =>
        StartGameAsync((RoomObjectId?)clockId, ct);

    /// <summary>Whether <paramref name="clockId"/> is the counter that owns the running game.</summary>
    public bool IsOwnedBy(RoomObjectId clockId) => IsGameRunning && _ownerId == clockId;

    /// <summary>
    /// The owning counter holds the game: nothing is played and nothing is scored until it goes
    /// on. False for any other counter, whose hold is its own.
    /// </summary>
    public async Task<bool> PauseGameAsync(RoomObjectId clockId, CancellationToken ct)
    {
        if (!IsOwnedBy(clockId) || IsGamePaused)
            return false;

        IsGamePaused = true;
        _pausedAt = UtcNow;

        await UpdateGameFurniAsync(RoomGameChange.Held, ct);

        return true;
    }

    /// <summary>The owning counter goes on with the game it held.</summary>
    public async Task<bool> ResumeGameAsync(RoomObjectId clockId, CancellationToken ct)
    {
        if (!IsOwnedBy(clockId) || !IsGamePaused)
            return false;

        EndPause();

        await UpdateGameFurniAsync(RoomGameChange.Held, ct);

        return true;
    }

    /// <summary>
    /// The owning counter ran out, was reset or was picked up: the game ends and is scored. False
    /// for any other counter, which ends nothing.
    /// </summary>
    public async Task<bool> EndGameAsync(RoomObjectId clockId, CancellationToken ct)
    {
        if (!IsOwnedBy(clockId))
            return false;

        await EndGameAsync(ct);

        return true;
    }

    private void EndPause()
    {
        if (_pausedAt is { } pausedAt)
            _pausedFor += UtcNow - pausedAt;

        _pausedAt = null;
        IsGamePaused = false;
    }

    /// <summary>How long the game was played, the time it was held left out.</summary>
    private TimeSpan PlayedTime() => UtcNow - _startedAt - _pausedFor;

    private async Task StartGameAsync(RoomObjectId? ownerId, CancellationToken ct)
    {
        Array.Clear(_teamScores);
        Array.Clear(_teamScoredAt);
        _scoreGrants.Clear();
        ResetFinish();

        await FreezeSystem.StartAsync(ct);

        IsGameRunning = true;
        IsGamePaused = false;
        _ownerId = ownerId;
        _startedAt = UtcNow;
        _pausedAt = null;
        _pausedFor = TimeSpan.Zero;

        await UpdateGameFurniAsync(RoomGameChange.Started, ct);

        await _roomGrain.PublishRoomEventAsync(
            new GameStartedEvent
            {
                RoomId = _roomGrain.RoomId,
                CausedBy = ActionContext.CreateForSystem(_roomGrain.RoomId),
            },
            ct
        );
    }

    /// <summary>Ends the running game and scores it, whoever owns it.</summary>
    public async Task EndGameAsync(CancellationToken ct)
    {
        if (!IsGameRunning)
            return;

        EndPause();

        var ownerId = _ownerId;

        IsGameRunning = false;
        _ownerId = null;

        await RecordHighscoresAsync(ct);

        // The counter that owned the game holds (the official Banzai counter shows Paused). Any
        // other counter counts on: the game was no longer its own.
        if (
            ownerId is { } id
            && FurniModule.TryGetItem(id, out var counter)
            && counter.Logic is IWiredClock owner
        )
            await owner.OnGameEndedAsync(ct);

        await UpdateGameFurniAsync(RoomGameChange.Ended, ct);

        await _roomGrain.PublishRoomEventAsync(
            new GameEndedEvent
            {
                RoomId = _roomGrain.RoomId,
                CausedBy = ActionContext.CreateForSystem(_roomGrain.RoomId),
            },
            ct
        );

        BeginFinish();
    }

    /// <summary>
    /// Sends the room every game furni that changed and was not sent yet, the ones that changed
    /// by themselves (<see cref="RoomGameChange.Furni"/>) included, together in one update. A step
    /// on one is sent at once: Habbo's steps fall on the beat.
    /// </summary>
    public async Task SendGameFurniAsync(CancellationToken ct)
    {
        await UpdateGameFurniAsync(RoomGameChange.Furni, ct);

        TimerSystem.Cancel(FURNI_TIMER_KEY);

        List<(RoomObjectId, StuffDataSnapshot)> changed = [];

        foreach (var id in _changedFurniIds)
        {
            if (FurniModule.TryGetItem(id, out var item))
                changed.Add((id, item.Logic.StuffData.GetSnapshot()));
        }

        _changedFurniIds.Clear();

        if (changed.Count > 0)
            _roomGrain.SendComposerToRoomAndForget(
                new ObjectsDataUpdateMessageComposer { StuffDatas = changed }
            );
    }

    /// <summary>
    /// Sends them on the next 500 ms beat of the room's clock instead. The tiles a kicked puck
    /// passed changed together on the beat, not with each of its moves (official client capture
    /// 2026-10-26, session 012541 t 1546.6-1547.6: [T7,5=3 T8,5=4] at 1547.06, T9,5=3 at 1547.54),
    /// and what a wired box changed in the game went out there too, 200-350 ms after the box: the
    /// lit tiles with the scoreboard back at 0, the points of Give Score, the gates of Join Team
    /// (2026-12-24, qlab-ctx30 and qlab-ctx32). The states are set at once, and "Furni State Is
    /// Changed" fired with the box.
    /// </summary>
    public void SendGameFurniOnBeat()
    {
        if (TimerSystem.IsPending(FURNI_TIMER_KEY))
            return;

        TimerSystem.ScheduleAt(FURNI_TIMER_KEY, NextBeatMs(), SendGameFurniAsync);
    }

    /// <summary>The next beat of the room, which the game's furni and Freeze keep to.</summary>
    internal long NextBeatMs() => _roomGrain.AlignToNextBoundary(NowMs() + 1, BEAT_MS);

    /// <summary>The beat the room is on, however late in it the work runs.</summary>
    internal long BeatMs() => NextBeatMs() - BEAT_MS;

    /// <summary>
    /// Hands the room's highscore boards the teams that played: each team's score and the names
    /// of its players, and how long the game ran.
    /// </summary>
    /// <summary>
    /// <c>:resetscores</c>: "Do you really want to reset the leaderboards in this room?"
    /// (<c>room.confirm.resetscores</c>), which the Flash client asks of the room's owner, a
    /// controller of every room or anyone with rights (<c>SessionDataManager.resetScores</c>).
    /// Every highscore board in the room is emptied. Null for anyone without rights; otherwise
    /// how many boards there were.
    /// </summary>
    public async Task<int?> ResetHighscoresAsync(ActionContext ctx, CancellationToken ct)
    {
        if (await SecurityModule.GetControllerLevelAsync(ctx) < RoomControllerType.Rights)
            return null;

        var boards = FurniModule.LogicsOf<FurnitureHighscoreLogic>();

        foreach (var board in boards)
            await board.ResetAsync(UtcNow, ct);

        return boards.Length;
    }

    private async Task RecordHighscoresAsync(CancellationToken ct)
    {
        var boards = FurniModule.LogicsOf<FurnitureHighscoreLogic>();

        if (boards.IsEmpty)
            return;

        var teams = new List<(int Score, IReadOnlyList<string> Users)>();

        for (var team = GameTeamType.Red; team <= GameTeamType.Yellow; team++)
        {
            // The players' names (inference: no capture of a bot on a team when a game ended).
            var users = GetTeamMembers(team)
                .Select(avatarId =>
                    AvatarModule.TryGetAvatar(avatarId, out var avatar) && avatar is IRoomPlayer
                        ? avatar.Name
                        : null
                )
                .OfType<string>()
                .ToList();

            if (users.Count > 0)
                teams.Add((_teamScores[(int)team], users));
        }

        var now = UtcNow;
        var seconds = (int)Math.Max(0, PlayedTime().TotalSeconds);

        foreach (var board in boards)
            await board.RecordGameAsync(teams, seconds, now, ct);
    }

    /// <summary>
    /// Tells the game furni what changed. The states that changed with it go to the room
    /// together, on the next beat (<see cref="SendGameFurniOnBeat"/>).
    /// </summary>
    private async Task UpdateGameFurniAsync(RoomGameChange change, CancellationToken ct)
    {
        foreach (var furni in FurniModule.LogicsOf<IRoomGameFurni>())
        {
            if (await furni.OnGameChangedAsync(change, ct))
                _changedFurniIds.Add(furni.Context.ObjectId);
        }

        if (_changedFurniIds.Count > 0)
            SendGameFurniOnBeat();
    }

    private async Task PublishTeamChangedAsync(
        IRoomAvatar avatar,
        GameTeamType team,
        CancellationToken ct
    )
    {
        var playerId = avatar is IRoomPlayer player ? player.PlayerId : default;

        // The client has a playing mode of its own (it hides what gets in the way of a game);
        // being on a team is what puts a player in it.
        if (playerId != default)
            SendPlayingGame(playerId, team != GameTeamType.None);

        await UpdateGameFurniAsync(RoomGameChange.Teams, ct);

        await _roomGrain.PublishRoomEventAsync(
            new GameTeamChangedEvent
            {
                RoomId = _roomGrain.RoomId,
                CausedBy = ActionContext.CreateForSystem(_roomGrain.RoomId),
                AvatarId = avatar.ObjectId,
                PlayerId = playerId,
                Team = team,
            },
            ct
        );
    }

    private void SendPlayingGame(PlayerId playerId, bool isPlaying) =>
        _roomGrain
            ._grainFactory.SendComposerToPlayerAsync(
                playerId,
                new YouArePlayingGameMessageComposer { IsPlaying = isPlaying },
                CancellationToken.None
            )
            .LogAndForget(Logger, "tell player {PlayerId} whether they are playing", playerId);

    private static bool IsTeam(GameTeamType team) =>
        team is >= GameTeamType.Red and <= GameTeamType.Yellow;

    private int GetTeamEffectId(GameTeamType team, WiredTeamType teamType)
    {
        var effectIds = teamType switch
        {
            WiredTeamType.BattleBanzai => RoomConfig.BanzaiTeamEffectIds,
            WiredTeamType.Freeze => RoomConfig.FreezeTeamEffectIds,
            _ => RoomConfig.GameTeamEffectIds,
        };

        return (int)team < effectIds.Length ? effectIds[(int)team] : NO_EFFECT;
    }

    private async Task ForgetAvatarAsync(RoomObjectId avatarId, CancellationToken ct)
    {
        var wasOnTeam = _teamByAvatarId.Remove(avatarId);

        _teamEffectByAvatarId.Remove(avatarId);
        _teamTypeByAvatarId.Remove(avatarId);

        foreach (var key in _scoreGrants.Keys.Where(x => x.avatarId == avatarId).ToList())
            _scoreGrants.Remove(key);

        if (wasOnTeam)
            await UpdateGameFurniAsync(RoomGameChange.Teams, ct);
    }
}
