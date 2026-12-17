using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Action;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.Bot;
using Turbo.Primitives.Rooms.Events.Game;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// The room's tag games: ice tag, roller skating and bunny run, each the furni whose furni data
/// carries its number (<see cref="FurnitureTagFieldLogic"/>, <see cref="FurnitureTagPoleLogic"/>).
/// They are no part of the room's team game and no counter starts them. The rules are Arcturus
/// Morningstar's (<c>TagGame</c>), an inference with no official capture:
/// <list type="bullet">
/// <item>A player on a field of a game skates in it and wears its effect; one who steps off every
/// field of it is out and bare again. A player skates in one game at a time.</item>
/// <item>A game has a tagger for each of its poles in the room, and none without one: its field is
/// then only skated on, as the roller rink always is, which has no pole. A skater who steps on the
/// field while a pole is free is its tagger, so the first on the ice is "it". When a tagger leaves
/// or a pole is put down, the skater longest in the game takes the place at once. Arcturus gives
/// it to the next skater to take a step; a furni here hears of a step only when it comes from
/// other furni, so on a field of one piece nobody would be it.</item>
/// <item>A tagger standing still who looks at a tile beside them hands their place to the skater on
/// it, and its pole lights for <see cref="FurnitureTagPoleLogic.FLASH_MS"/>.</item>
/// </list>
/// </summary>
public sealed class RoomTagSystem(RoomGrain roomGrain)
    : RoomGrainComponent(roomGrain),
        IRoomEventListener
{
    private const int NO_EFFECT = 0;

    private sealed class TagGame
    {
        public TagEffects Effects;

        /// <summary>The skaters, the longest in the game first.</summary>
        public readonly List<RoomObjectId> Skaters = [];

        /// <summary>The taggers, each with the pole whose place they hold.</summary>
        public readonly Dictionary<RoomObjectId, RoomObjectId> PoleByTagger = [];
    }

    /// <summary>
    /// The achievements of each tag game, by its number in the field's furni data: the field
    /// tiles in the owner's room, a tag taken, a minute skated. Null where the Habbo pack has
    /// none (nobody is rewarded for being caught on the rink, or for running with the bunnies).
    /// Arcturus Morningstar feeds the tiles and the minutes (<c>InteractionIceTagField</c>,
    /// <c>InteractionRollerskateField</c>, <c>InteractionBunnyrunField</c>) and never the tag.
    /// </summary>
    private static readonly Dictionary<
        int,
        (string Tiles, string? Tagged, string? Minutes)
    > Records = new()
    {
        [1] = ("taga", "tagb", "tagc"),
        [2] = ("rbtaga", null, "rbtagc"),
        [3] = ("rbbunnytag", null, null),
    };

    private readonly Dictionary<int, TagGame> _games = [];
    private readonly Dictionary<RoomObjectId, int> _gameByAvatarId = [];

    /// <summary>Who each skater is and when they stepped onto the field (room clock).</summary>
    private readonly Dictionary<RoomObjectId, (PlayerId PlayerId, long SinceMs)> _skating = [];

    public Task OnRoomEventAsync(RoomEvent evt, CancellationToken ct) =>
        evt switch
        {
            PlayerLeftEvent left => LeaveAsync(left.ObjectId, ct),
            BotRemovedEvent removed => LeaveAsync(removed.ObjectId, ct),
            _ => Task.CompletedTask,
        };

    /// <summary>The tag game an avatar skates in, or null.</summary>
    public int? GameOf(RoomObjectId avatarId) =>
        _gameByAvatarId.TryGetValue(avatarId, out var gameId) ? gameId : null;

    public bool IsTagger(RoomObjectId avatarId) =>
        _gameByAvatarId.TryGetValue(avatarId, out var gameId)
        && _games[gameId].PoleByTagger.ContainsKey(avatarId);

    /// <summary>A player stepped onto a field: they skate, and are a tagger where a pole is free.</summary>
    public async Task StepOnFieldAsync(
        IRoomPlayer player,
        int gameId,
        TagEffects effects,
        CancellationToken ct
    )
    {
        if (_gameByAvatarId.TryGetValue(player.ObjectId, out var current) && current != gameId)
            return;

        if (!_games.TryGetValue(gameId, out var game))
            _games[gameId] = game = new TagGame();

        game.Effects = effects;

        var joined = !game.Skaters.Contains(player.ObjectId);

        if (joined)
        {
            game.Skaters.Add(player.ObjectId);
            _skating[player.ObjectId] = (player.PlayerId, NowMs());
        }

        _gameByAvatarId[player.ObjectId] = gameId;

        if (
            !game.PoleByTagger.ContainsKey(player.ObjectId)
            && FreePole(gameId, game, without: null) is { } poleId
        )
            game.PoleByTagger[player.ObjectId] = poleId;
        else if (!joined)
            return;

        await DressAsync(game, player, ct);
    }

    /// <summary>
    /// Every skater of a game who stands on none of its fields is out. Asked once a step off a
    /// field is settled, and when a field is taken away (<paramref name="withoutFieldId"/>).
    /// </summary>
    public async Task SettleAsync(int gameId, RoomObjectId? withoutFieldId, CancellationToken ct)
    {
        if (!_games.TryGetValue(gameId, out var game))
            return;

        foreach (var avatarId in game.Skaters.ToArray())
        {
            if (
                AvatarModule.TryGetAvatar(avatarId, out var avatar)
                && IsOnField(avatar, gameId, withoutFieldId)
            )
                continue;

            await LeaveAsync(avatarId, ct);
        }
    }

    /// <summary>
    /// A player looked at a tile. A tagger standing still beside it tags the skater there.
    /// </summary>
    public async Task<bool> TagAsync(ActionContext ctx, int x, int y, CancellationToken ct)
    {
        if (
            !AvatarModule.TryGetPlayer(ctx.PlayerId, out var tagger)
            || tagger.IsWalking
            || !_gameByAvatarId.TryGetValue(tagger.ObjectId, out var gameId)
            || !_games[gameId].PoleByTagger.TryGetValue(tagger.ObjectId, out var poleId)
            || Math.Max(Math.Abs(tagger.X - x), Math.Abs(tagger.Y - y)) != 1
        )
            return false;

        var game = _games[gameId];
        var tagged = AvatarModule
            .GetAvatarsOnTile(MapModule.ToIdx(x, y))
            .OfType<IRoomPlayer>()
            .FirstOrDefault(skater =>
                game.Skaters.Contains(skater.ObjectId)
                && !game.PoleByTagger.ContainsKey(skater.ObjectId)
            );

        if (tagged is null)
            return false;

        game.PoleByTagger.Remove(tagger.ObjectId);
        game.PoleByTagger[tagged.ObjectId] = poleId;

        await DressAsync(game, tagger, ct);
        await DressAsync(game, tagged, ct);

        if (
            FurniModule.TryGetFloorItem(poleId, out var pole)
            && pole.Logic is FurnitureTagPoleLogic logic
        )
            await logic.FlashAsync();

        if (Records.GetValueOrDefault(gameId).Tagged is { } record)
            GameSystem.RecordFacts(
                (tagged.PlayerId, AchievementSources.ROOM_GAME_ACTION, record, 1)
            );

        await _roomGrain.PublishRoomEventAsync(
            new TagHandedEvent
            {
                RoomId = _roomGrain.RoomId,
                CausedBy = ctx,
                TagGameId = gameId,
                TaggerId = tagger.ObjectId,
                TaggedId = tagged.ObjectId,
            },
            ct
        );

        return true;
    }

    /// <summary>
    /// A field tile was put down: the room's owner has that many of the game's tiles in a room
    /// ("for putting %limit% ice patches in your room"), whoever placed it.
    /// </summary>
    public void CountFields(int gameId)
    {
        if (!Records.TryGetValue(gameId, out var record))
            return;

        var tiles = FurniModule
            .Items.Select(item => item.Logic)
            .OfType<FurnitureTagFieldLogic>()
            .Count(field => field.TagGameId == gameId);

        GameSystem.RecordFacts(
            (
                State.RoomSnapshot?.OwnerId ?? default,
                AchievementSources.ROOM_GAME_FURNI,
                record.Tiles,
                tiles
            )
        );
    }

    /// <summary>A pole was put down: the skater longest in its game is its tagger.</summary>
    public Task AddPoleAsync(int gameId, CancellationToken ct) =>
        _games.TryGetValue(gameId, out var game)
            ? FillPolesAsync(gameId, game, without: null, ct)
            : Task.CompletedTask;

    /// <summary>A pole is taken away: its tagger skates on as one only where another is free.</summary>
    public async Task ForgetPoleAsync(int gameId, RoomObjectId poleId, CancellationToken ct)
    {
        if (!_games.TryGetValue(gameId, out var game))
            return;

        foreach (var (taggerId, held) in game.PoleByTagger.ToArray())
        {
            if (held != poleId)
                continue;

            game.PoleByTagger.Remove(taggerId);

            await FillPolesAsync(gameId, game, without: poleId, ct);

            if (AvatarModule.TryGetAvatar(taggerId, out var avatar) && avatar is IRoomPlayer p)
                await DressAsync(game, p, ct);
        }
    }

    private async Task LeaveAsync(RoomObjectId avatarId, CancellationToken ct)
    {
        if (!_gameByAvatarId.Remove(avatarId, out var gameId))
            return;

        var game = _games[gameId];

        game.Skaters.Remove(avatarId);
        game.PoleByTagger.Remove(avatarId);

        // The whole minutes of this stay on the field; what is left of a minute is not kept.
        if (
            _skating.Remove(avatarId, out var skating)
            && Records.GetValueOrDefault(gameId).Minutes is { } minutes
        )
            GameSystem.RecordFacts(
                (
                    skating.PlayerId,
                    AchievementSources.ROOM_GAME_ACTION,
                    minutes,
                    (long)TimeSpan.FromMilliseconds(NowMs() - skating.SinceMs).TotalMinutes
                )
            );

        if (game.Skaters.Count == 0)
            _games.Remove(gameId);

        await FillPolesAsync(gameId, game, without: null, ct);

        // Only the game's own effect comes off: one put on since is theirs to keep.
        if (
            AvatarModule.TryGetAvatar(avatarId, out var avatar)
            && avatar.EffectId != NO_EFFECT
            && game.Effects.Has(avatar.EffectId)
        )
            await AvatarModule.SetAvatarEffectAsync(avatarId, NO_EFFECT, ct);
    }

    /// <summary>The skater's or the tagger's effect of the game, by what the player is in it now.</summary>
    private async Task DressAsync(TagGame game, IRoomPlayer player, CancellationToken ct)
    {
        var female = player.Gender == AvatarGenderType.Female;
        var effect = game.PoleByTagger.ContainsKey(player.ObjectId)
            ? (female ? game.Effects.FemaleTagger : game.Effects.MaleTagger)
            : (female ? game.Effects.Female : game.Effects.Male);

        // A game with no effect for its skaters (bunny run) takes only its own off.
        if (effect == NO_EFFECT && !game.Effects.Has(player.EffectId))
            return;

        if (player.EffectId != effect)
            await AvatarModule.SetAvatarEffectAsync(player.ObjectId, effect, ct);
    }

    private IEnumerable<FurnitureTagPoleLogic> Poles(int gameId, RoomObjectId? without) =>
        FurniModule
            .Items.Where(item => item.ObjectId != without)
            .Select(item => item.Logic)
            .OfType<FurnitureTagPoleLogic>()
            .Where(pole => pole.TagGameId == gameId);

    /// <summary>A pole of the game nobody holds the place of, or null.</summary>
    private RoomObjectId? FreePole(int gameId, TagGame game, RoomObjectId? without) =>
        Poles(gameId, without)
            .Where(pole => !game.PoleByTagger.ContainsValue(pole.ObjectId))
            .Select(pole => (RoomObjectId?)pole.ObjectId)
            .FirstOrDefault();

    /// <summary>Gives each free pole to the skater longest in the game who holds none.</summary>
    private async Task FillPolesAsync(
        int gameId,
        TagGame game,
        RoomObjectId? without,
        CancellationToken ct
    )
    {
        while (
            FreePole(gameId, game, without) is { } poleId
            && game.Skaters.Find(id => !game.PoleByTagger.ContainsKey(id)) is { Value: > 0 } nextId
            && AvatarModule.TryGetAvatar(nextId, out var next)
            && next is IRoomPlayer skater
        )
        {
            game.PoleByTagger[nextId] = poleId;

            await DressAsync(game, skater, ct);
        }
    }

    private bool IsOnField(IRoomAvatar avatar, int gameId, RoomObjectId? withoutFieldId)
    {
        // Mid-step an avatar is already on the tile it steps onto, though its position is not.
        var tileIdx = MapModule.TileOf(avatar);

        return MapModule.TryGetHighestFloorItem(tileIdx, out var item)
            && item.ObjectId != withoutFieldId
            && item.Logic is FurnitureTagFieldLogic field
            && field.TagGameId == gameId;
    }
}
