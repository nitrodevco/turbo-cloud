using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// How a room game finishes. A Battle Banzai game that ended went on in the room's 500 ms beats
/// (official client capture 2026-10-26, session 012541, three games, 3/3; the first the next beat
/// after Game Ends, 2026-12-24, qlab-ctx32 s1, s3 and s6): on the first the winning team's players
/// waved (Expression 1) and the achievements of the game came, and the field showed who won (<see cref="RoomGameChange.EndBeat"/>). Teams,
/// their effects and the scoreboards stayed as they were until the next start.
/// </summary>
public sealed partial class RoomGameSystem
{
    /// <summary>The beats of a finish: the tiles' last flash came on the 11th (3/3).</summary>
    public const int END_BEATS = 11;

    private const int BEAT_MS = 500;

    // The game is no furni; its timers keep keys no room object has.
    private static readonly RoomObjectId FINISH_TIMER_KEY = int.MinValue + 1;
    private static readonly RoomObjectId FURNI_TIMER_KEY = int.MinValue + 2;

    /// <summary>
    /// The achievements a game hands its players at the end, by the kind of team they played in:
    /// "For gaining %limit% participation points in Battle Banzai" and "... victory points"
    /// (<c>badge_desc_ACH_BattleBallPlayer</c>, <c>_BattleBallWinner</c>). Only the games here
    /// finish with waves and achievements.
    /// </summary>
    private static readonly Dictionary<WiredTeamType, (string Player, string Winner)> GameRecords =
        new()
        {
            [WiredTeamType.BattleBanzai] = ("battleballplayer", "battleballwinner"),
            // "For gaining %limit% participation points in Freeze" and "... victory points"
            // (badge_desc_ACH_FreezePlayer, _FreezeWinner). Inference: counted as Banzai's are.
            [WiredTeamType.Freeze] = ("freezeplayer", "freezewinner"),
        };

    private const string PLAYER_EXPERIENCE = "gameplayerexperience";
    private const string AUTHOR_EXPERIENCE = "gameauthorexperience";
    private const string TILES_LOCKED = "battleballtileslocked";

    private readonly Dictionary<RoomObjectId, int> _tilesLockedByAvatarId = [];

    /// <summary>
    /// Avatars the game put out of their team before it ended (a Freeze player out of lives),
    /// with the team they played in: the game still counts them as its players at the end.
    /// </summary>
    private readonly Dictionary<RoomObjectId, (GameTeamType Team, WiredTeamType Type)> _retired =
    [];

    /// <summary>The beat of the last game's finish, 1 to <see cref="END_BEATS"/>; 0 before it.</summary>
    public int EndBeat { get; private set; }

    /// <summary>The team that won the last game; none when no team scored.</summary>
    public GameTeamType WinningTeam { get; private set; }

    /// <summary>
    /// Whether the game that ended leaves its field dark instead of showing who won: one that
    /// began while the last one's finish still ran and ended with its last tile locked. That tile
    /// went to 0 with the point it gave, and nothing flashed after it (official client capture
    /// 2026-12-24 and 25, 3/3: qlab-ctx45, qlab-ctx50 y2 and y3, started 1.5 to 4 s after an end).
    /// Begun as early and stopped instead it flashed (1/1, qlab-ctx51 z2), and so did a field
    /// locked whole in a game begun 8 s after an end or later (5/5, qlab-ctx33, ctx36 and ctx49).
    /// </summary>
    public bool EndsDark { get; private set; }

    private bool _finishing;
    private bool _startedInFinish;
    private int _playedSeconds;

    /// <summary>
    /// Banzai tiles a player locked, the ones their lock closed in included: the achievement got
    /// them all at the game's end (G1 9 locks and 1 fill +10, G3 8 and 1 +9, G2 none; 2/2).
    /// </summary>
    public void CountTilesLocked(RoomObjectId avatarId, int tiles)
    {
        _tilesLockedByAvatarId.TryGetValue(avatarId, out var counted);
        _tilesLockedByAvatarId[avatarId] = counted + tiles;
    }

    /// <summary>Whether the room has Banzai tiles and every one is locked: none can change any more.</summary>
    public bool IsBanzaiFieldLocked()
    {
        var tiles = FurniModule.LogicsOf<FurnitureBattleBanzaiTileLogic>();

        return !tiles.IsEmpty && tiles.All(x => x.IsLocked);
    }

    /// <summary>
    /// A Banzai tile locked: the game ends and is scored once it was the last one, as in Arcturus
    /// Morningstar (<c>BattleBanzaiGame.run</c>). A game Freeze is still played in goes on, as one
    /// Freeze is decided in goes on for Banzai.
    /// </summary>
    public async Task EndIfBanzaiFieldLockedAsync(CancellationToken ct)
    {
        if (!IsGameRunning || FreezeSystem.IsUndecided || !IsBanzaiFieldLocked())
            return;

        EndsDark = _startedInFinish;

        await EndGameAsync(ct);
    }

    /// <summary>
    /// The game takes an avatar out of its team while it runs (Freeze: out of lives). They leave
    /// the team as anyone does, and stay a player of this game for its records.
    /// </summary>
    public async Task<bool> RetireFromTeamAsync(RoomObjectId avatarId, CancellationToken ct)
    {
        var team = GetTeam(avatarId);

        if (team == GameTeamType.None)
            return false;

        _retired[avatarId] = (team, GetTeamType(avatarId));

        return await LeaveTeamAsync(avatarId, ct);
    }

    /// <summary>
    /// Records achievement facts of a game as they happen, without the room waiting for the
    /// write: (player, source, the achievement's name, amount).
    /// </summary>
    public void RecordFacts(params (PlayerId, string Source, string Value, long Amount)[] facts) =>
        RecordFactsAsync(facts, CancellationToken.None)
            .LogAndForget(
                Logger,
                "record the game achievement facts of room {RoomId}",
                _roomGrain.RoomId
            );

    private async Task RecordFactsAsync(
        IReadOnlyCollection<(PlayerId PlayerId, string Source, string Value, long Amount)> facts,
        CancellationToken ct
    )
    {
        if (!facts.Any(x => x.Amount > 0 && x.PlayerId.Value > 0))
            return;

        await using var db = await _roomGrain._dbCtxFactory.CreateDbContextAsync(ct);

        foreach (var (playerId, source, value, amount) in facts)
        {
            if (amount > 0 && playerId.Value > 0)
                _roomGrain._achievementFacts.Record(
                    db,
                    playerId,
                    new()
                    {
                        Source = source,
                        Value = value,
                        Amount = amount,
                        OperationId = Guid.NewGuid().ToString("N"),
                        OccurredAtUtc = UtcNow.UtcDateTime,
                    }
                );
        }

        await db.SaveChangesAsync(ct);
    }

    private void ResetFinish()
    {
        TimerSystem.Cancel(FINISH_TIMER_KEY);
        _startedInFinish = _finishing;
        _finishing = false;
        EndsDark = false;
        _tilesLockedByAvatarId.Clear();
        _retired.Clear();
        EndBeat = 0;
        WinningTeam = GameTeamType.None;
    }

    private void BeginFinish()
    {
        EndBeat = 0;
        _finishing = true;
        WinningTeam = FindWinner();
        _playedSeconds = (int)Math.Max(0, Math.Round(PlayedTime().TotalSeconds));

        TimerSystem.ScheduleAt(FINISH_TIMER_KEY, NextBeatMs(), OnEndBeatAsync);
    }

    private async Task OnEndBeatAsync(CancellationToken ct)
    {
        if (IsGameRunning)
            return;

        EndBeat++;

        if (EndBeat == 1)
        {
            WaveWinners();
            await RecordGameAsync(ct);
        }

        await UpdateGameFurniAsync(RoomGameChange.EndBeat, ct);
        await SendGameFurniAsync(ct);

        if (EndBeat < END_BEATS)
            TimerSystem.ScheduleAt(FINISH_TIMER_KEY, NextBeatMs(), OnEndBeatAsync);
        else
            _finishing = false;
    }

    /// <summary>
    /// The team placed first among the teams that played. Inference: a game nobody scored in has
    /// no winner (every recorded game had one, G1 10:2, G2 1:0, G3 9:0).
    /// </summary>
    private GameTeamType FindWinner()
    {
        var winner = GameTeamType.None;

        for (var team = GameTeamType.Red; team <= GameTeamType.Yellow; team++)
        {
            if (GetScore(team) <= 0 || !GameMembers(team).Any())
                continue;

            if (winner == GameTeamType.None || PlacesAbove((int)team, (int)winner))
                winner = team;
        }

        return winner;
    }

    /// <summary>
    /// The avatars of a team who joined it for a game in <see cref="GameRecords"/>, the ones the
    /// game put out included, each with the kind of team they played in.
    /// </summary>
    private IEnumerable<(RoomObjectId Id, WiredTeamType Type)> GameMembers(GameTeamType team) =>
        GetTeamMembers(team)
            .Select(id => (Id: id, Type: GetTeamType(id)))
            .Concat(
                _retired
                    .Where(x => x.Value.Team == team && !_teamByAvatarId.ContainsKey(x.Key))
                    .Select(x => (Id: x.Key, x.Value.Type))
            )
            .Where(x => GameRecords.ContainsKey(x.Type));

    // Only the winners waved; the losers did not (3/3).
    private void WaveWinners()
    {
        if (WinningTeam == GameTeamType.None)
            return;

        foreach (var (avatarId, _) in GameMembers(WinningTeam).ToList())
            AvatarModule
                .SetAvatarExpressionAsync(
                    avatarId,
                    AvatarExpressionType.Wave,
                    CancellationToken.None
                )
                .LogAndForget(Logger, "wave the winners in room {RoomId}", _roomGrain.RoomId);
    }

    /// <summary>
    /// The game's achievements, all at its end and none while it ran (official client capture
    /// 2026-10-26, session 012541; progress before and after G2 and G3, 2/2 each): every player
    /// gets their game's player record by the seconds played (G2 300 s +300, G3 60 s +60) and the
    /// Banzai tiles they locked; the room's owner gets <c>GameAuthorExperience</c> by the players
    /// times the seconds (2 players: G2 +600, G3 +120); the winners get their game's winner record
    /// and <c>GamePlayerExperience</c>, by the same product (G3 +120 each, 1/1; nothing when lost).
    /// Inference: every recorded game had two players, so "the players times the seconds" is not
    /// told apart from "twice the seconds" by them.
    /// </summary>
    private async Task RecordGameAsync(CancellationToken ct)
    {
        var players =
            new List<(
                PlayerId Id,
                RoomObjectId AvatarId,
                GameTeamType Team,
                (string Player, string Winner) Record
            )>();

        for (var team = GameTeamType.Red; team <= GameTeamType.Yellow; team++)
        {
            foreach (var (avatarId, type) in GameMembers(team))
            {
                if (
                    AvatarModule.TryGetAvatar(avatarId, out var avatar)
                    && avatar is IRoomPlayer player
                )
                    players.Add((player.PlayerId, avatarId, team, GameRecords[type]));
            }
        }

        if (players.Count == 0)
            return;

        var points = players.Count * _playedSeconds;
        var facts = new List<(PlayerId, string Source, string Value, long Amount)>();

        foreach (var (playerId, avatarId, team, record) in players)
        {
            facts.Add(
                (playerId, AchievementSources.ROOM_GAME_POINTS, record.Player, _playedSeconds)
            );

            if (_tilesLockedByAvatarId.TryGetValue(avatarId, out var tiles) && tiles > 0)
                facts.Add(
                    (playerId, AchievementSources.BATTLEBALL_TILE_LOCKED, TILES_LOCKED, tiles)
                );

            if (team != WinningTeam)
                continue;

            facts.Add((playerId, AchievementSources.ROOM_GAME_POINTS, record.Winner, points));
            facts.Add((playerId, AchievementSources.ROOM_GAME_POINTS, PLAYER_EXPERIENCE, points));
        }

        if (State.RoomSnapshot?.OwnerId is { Value: > 0 } ownerId)
            facts.Add((ownerId, AchievementSources.ROOM_GAME_POINTS, AUTHOR_EXPERIENCE, points));

        await RecordFactsAsync(facts, ct);
    }
}
