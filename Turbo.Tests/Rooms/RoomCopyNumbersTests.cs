using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Gamedata;
using Turbo.Database.Entities.Pets;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The clothing, effects and pets of a hotel's own in a room that goes to another hotel
/// (<c>docs/packs.md</c>, <i>Names in place of numbers</i>): the file names them, and the room
/// built from it wears them under the other hotel's numbers.
/// </summary>
public sealed class RoomCopyNumbersTests : IDisposable
{
    private const string GATE = "fball_gate";
    private const string GIVE_EFFECT = "wf_act_give_effect";
    private const string BOT_CLOTHES = "wf_act_bot_clothes";

    private readonly RoomCopyWorld _here = new();
    private readonly RoomCopyWorld _there = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _here.Dispose();
        _there.Dispose();
    }

    [Fact]
    public async Task A_room_wears_the_same_clothes_effects_and_pets_under_another_hotels_numbers()
    {
        HotelHas(_here, piece: 20_001, effect: 501, pet: 101);
        HotelHas(_there, piece: 20_007, effect: 507, pet: 107);

        var file = await ShareAsync(Room(20_001, 501, 101));

        file.Bots.Single().Figure.Should().Be("hd-180-1.cc-{neon-jacket}-92");
        file.Pets.Single().Figure.Should().StartWith("{dragonfly} ");
        DataOf(file, "mannequin").Map[MannequinData.FIGURE].Should().Be("cc-{neon-jacket}-92");
        DataOf(file, GATE).Value.Should().Be("cc-{neon-jacket}-92,hd-600-1");
        WiredOf(file, BOT_CLOTHES).Text.Should().Be("Robbie\thd-180-1.cc-{neon-jacket}-92");
        (WiredOf(file, GIVE_EFFECT).Effect, WiredOf(file, GIVE_EFFECT).Ints[0])
            .Should()
            .Be(("{neonglow}", 0));

        var built = await _there.BuildAsync(file, Ct);

        built.Plan.MissingContent.Should().BeEmpty();

        await using (var db = await _there.World.Db.CreateDbContextAsync(Ct))
        {
            (await db.Bots.AsNoTracking().SingleAsync(Ct))
                .Figure.Should()
                .Be("hd-180-1.cc-20007-92");
            (await db.Pets.AsNoTracking().SingleAsync(Ct)).TypeId.Should().Be(107);
        }

        // The other hotel's own file of the room names them as the first did.
        var again = await ExportAsync(_there, built.RoomId);

        again.Bots.Single().Figure.Should().Be(file.Bots.Single().Figure);
        DataOf(again, GATE).Value.Should().Be(DataOf(file, GATE).Value);
        DataOf(again, "mannequin").Map.Should().BeEquivalentTo(DataOf(file, "mannequin").Map);
        WiredOf(again, BOT_CLOTHES).Text.Should().Be(WiredOf(file, BOT_CLOTHES).Text);
        WiredOf(again, GIVE_EFFECT).Effect.Should().Be("{neonglow}");

        _there
            .World.Rows()
            .Where(x => x.RoomEntityId == built.RoomId.Value)
            .Count(x => x.ExtraData?.Contains("cc-20007", StringComparison.Ordinal) == true)
            .Should()
            .Be(3, "the mannequin, the gate and the box that dresses a bot");
    }

    [Fact]
    public async Task What_the_hotel_has_not_is_named_in_the_plan_and_the_room_is_built_without_it()
    {
        HotelHas(_here, piece: 20_001, effect: 501, pet: 101);
        Define(_there);

        var file = await ShareAsync(Room(20_001, 501, 101));
        var plan = (await (await _there.ServiceAsync(Ct)).PlanAsync(file, Ct)).Value!;

        plan.MissingContent.Should()
            .BeEquivalentTo([
                ContentNames.ClothingPiece("neon-jacket"),
                ContentNames.Effect("neonglow"),
                ContentNames.Pet("dragonfly"),
            ]);

        await _there.BuildAsync(file, Ct);

        await using var db = await _there.World.Db.CreateDbContextAsync(Ct);

        (await db.Bots.AsNoTracking().SingleAsync(Ct)).Figure.Should().Be("hd-180-1");
        (await db.Pets.AsNoTracking().ToListAsync(Ct)).Should().BeEmpty();
    }

    private static void HotelHas(RoomCopyWorld hotel, int piece, int effect, int pet)
    {
        Define(hotel);
        hotel.World.Db.Insert(
            new FigureSetEntity
            {
                Id = piece,
                Name = "neon-jacket",
                Type = "cc",
                Gender = "U",
                HiddenLayers = string.Empty,
            }
        );
        hotel.World.Db.Insert(new AvatarEffectEntity { Id = effect, Library = "NeonGlow" });
        hotel.World.Db.Insert(new PetTypeEntity { Id = pet, Library = "dragonfly" });
    }

    private static void Define(RoomCopyWorld hotel)
    {
        hotel.Define("mannequin", "mannequin");
        hotel.Define(GATE, "clothing_change");
        hotel.Define(GIVE_EFFECT);
        hotel.Define(BOT_CLOTHES);
    }

    /// <summary>The room built on the first hotel, and the file another hotel gets of it.</summary>
    private async Task<RoomCopy> ShareAsync(RoomCopy room)
    {
        var copy = await ExportAsync(_here, (await _here.BuildAsync(room, Ct)).RoomId);

        return JsonSerializer.Deserialize<RoomCopy>(
            JsonSerializer.Serialize(copy, JsonSerializerOptions.Web),
            JsonSerializerOptions.Web
        )!;
    }

    private static async Task<RoomCopy> ExportAsync(RoomCopyWorld hotel, RoomId room) =>
        (await (await hotel.ServiceAsync(Ct)).ExportAsync(room, Ct))!;

    private static RoomCopyStuffData DataOf(RoomCopy copy, string name) =>
        copy.FloorItems.Single(x => x.Name == name).Data!;

    private static RoomCopyWired WiredOf(RoomCopy copy, string name) =>
        copy.FloorItems.Single(x => x.Name == name).Wired!;

    /// <summary>A room with one of each place that names them, in the first hotel's numbers.</summary>
    private static RoomCopy Room(int piece, int effect, int pet) =>
        new()
        {
            Format = RoomCopy.FORMAT,
            Version = RoomCopy.VERSION,
            Complete = true,
            Room = new()
            {
                Name = "Fitting room",
                OwnerName = "Someone",
                MaxUsers = 30,
                Settings = new(),
                Wired = new() { Timezone = string.Empty },
            },
            Model = new()
            {
                Name = "model",
                Map = ["0000", "0000", "0000"],
                DoorX = 0,
                DoorY = 0,
                DoorDirection = 2,
            },
            Paint = new(),
            FloorItems =
            [
                new()
                {
                    Id = 11,
                    Name = "mannequin",
                    X = 1,
                    Y = 0,
                    Data = new()
                    {
                        Kind = RoomCopyStuffKind.Map,
                        Map = new Dictionary<string, string?>
                        {
                            ["GENDER"] = "M",
                            [MannequinData.FIGURE] = $"cc-{piece}-92",
                            ["OUTFIT_NAME"] = "Neon",
                        },
                    },
                },
                new()
                {
                    Id = 12,
                    Name = GATE,
                    X = 2,
                    Y = 0,
                    Data = new()
                    {
                        Kind = RoomCopyStuffKind.Legacy,
                        Value = $"cc-{piece}-92,hd-600-1",
                    },
                },
                new()
                {
                    Id = 13,
                    Name = GIVE_EFFECT,
                    X = 3,
                    Y = 0,
                    Wired = new() { Kind = WiredType.Action, Ints = [effect] },
                },
                new()
                {
                    Id = 14,
                    Name = BOT_CLOTHES,
                    X = 1,
                    Y = 1,
                    Wired = new()
                    {
                        Kind = WiredType.Action,
                        Text = $"Robbie\thd-180-1.cc-{piece}-92",
                    },
                },
            ],
            Bots =
            [
                new()
                {
                    Name = "Robbie",
                    Motto = "Hi",
                    Figure = $"hd-180-1.cc-{piece}-92",
                    Gender = "M",
                    X = 2,
                    Y = 2,
                },
            ],
            Pets =
            [
                new()
                {
                    Name = "Buzz",
                    Figure = $"{pet} 1 D4D4D4",
                    Breed = 1,
                    X = 3,
                    Y = 2,
                    Level = 1,
                },
            ],
        };
}
