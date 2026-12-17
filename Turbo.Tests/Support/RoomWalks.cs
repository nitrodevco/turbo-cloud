using Turbo.Primitives.Pets;
using Turbo.Primitives.Pets.Snapshots;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Avatars.Bot;
using Turbo.Rooms.Object.Avatars.Pet;
using Turbo.Rooms.Object.Logic.Avatar;
using Xunit;

namespace Turbo.Tests.Support;

/// <summary>
/// Walks in a <see cref="WiredRoom"/> the way its tick runs them (a step, then the furni's timers
/// as time passes), and a pet and a bot to walk beside the users <see cref="WiredRoom.Enter"/>
/// stands in it: what a furni that answers who steps on it is tested with.
/// </summary>
public sealed class RoomWalks(WiredRoom room)
{
    /// <summary>Who owns the pet and the bot.</summary>
    private const int OWNER = 101;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private long _now;

    /// <summary>
    /// Walks the avatar towards a tile, a step a tick, and lets a second pass after each; where it
    /// stood after each tick.
    /// </summary>
    public async Task<List<(int X, int Y)>> WalkAsync(
        IRoomAvatar avatar,
        int x,
        int y,
        int ticks = 20
    )
    {
        await room.Harness.Module<RoomAvatarModule>().WalkAvatarToAsync(avatar, x, y, Ct);

        var path = new List<(int, int)> { (avatar.X, avatar.Y) };

        for (var tick = 0; tick < ticks; tick++)
        {
            _now += 10_000;
            await room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);
            path.Add((avatar.X, avatar.Y));

            await PassTimeAsync(TimeSpan.FromSeconds(1));
        }

        return path;
    }

    /// <summary>Room time passes, and the furni's timers it brings due run.</summary>
    public Task PassTimeAsync(TimeSpan time)
    {
        room.Clock.Advance(time);

        return room.Harness.Module<RoomTimerSystem>().ProcessTimersAsync(room.Harness.NowMs(), Ct);
    }

    public static PetSnapshot PetAt(int x, int y) =>
        new()
        {
            Id = 5,
            OwnerId = OWNER,
            OwnerName = "owner",
            RoomId = null,
            Name = "pet",
            Figure = new PetFigureSnapshot
            {
                TypeId = PetTypes.HORSE,
                PaletteId = 0,
                Color = "FFFFFF",
                BreedId = 0,
                CustomParts = [],
            },
            Level = 4,
            Experience = 0,
            Energy = 60,
            Nutrition = 70,
            Respect = 0,
            RarityLevel = 0,
            HasSaddle = false,
            AnyoneCanRide = false,
            HasBreedingPermission = false,
            X = x,
            Y = y,
            Z = 0,
            Rotation = 0,
            CreatedAtUtc = DateTime.UtcNow,
            WateredAtUtc = DateTime.UtcNow,
            HarvestedAtUtc = null,
        };

    public IRoomPet AddPet(int x, int y)
    {
        var pet = RoomPetAvatar.FromSnapshot(50, PetAt(x, y));
        pet.SetLogic(new PetLogic(new RoomPetContext(room.Harness.Room, pet)));
        pet.SetPosition(x, y);

        var state = room.Harness.State;

        state.AvatarsByObjectId[pet.ObjectId] = pet;
        state.AvatarsByPetId[pet.PetId] = pet.ObjectId;
        state.Pets.Add(pet);
        room.Map.AddAvatar(pet, false);

        return pet;
    }

    public IRoomBot AddBot(int x, int y)
    {
        var bot = new RoomBotAvatar
        {
            ObjectId = 60,
            BotId = 6,
            OwnerId = OWNER,
            OwnerName = "owner",
            RoomId = 1,
            Skills = [],
        };
        bot.SetLogic(new BotLogic(new RoomBotContext(room.Harness.Room, bot)));
        bot.SetPosition(x, y);

        var state = room.Harness.State;

        state.AvatarsByObjectId[bot.ObjectId] = bot;
        state.Bots.Add(bot);
        room.Map.AddAvatar(bot, false);

        return bot;
    }
}
