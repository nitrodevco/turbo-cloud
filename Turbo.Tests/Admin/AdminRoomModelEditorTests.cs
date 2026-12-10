using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Configuration;
using Turbo.Admin.Rooms;
using Turbo.Database.Entities.Players;
using Turbo.Database.Entities.Room;
using Turbo.Primitives.Navigator.Enums;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Providers;
using Turbo.Rooms.Exceptions;
using Turbo.Rooms.Providers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// The room models edited in the panel: a saved model is what the next room to load is built on,
/// one a room would not read is refused with why, a room's own floor plan is not the panel's to
/// change, and a model rooms are built on can't be removed.
/// </summary>
public sealed class AdminRoomModelEditorTests : IDisposable
{
    private const int STOCK = 1;
    private const int OWN = 2;
    private const int BROKEN = 3;
    private const int ROOM = 20;

    private readonly SqliteDb _db = new();
    private readonly RoomModelProvider _models;
    private readonly AdminRoomModelEditor _editor;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public AdminRoomModelEditorTests()
    {
        _db.Insert(
            new PlayerEntity
            {
                Id = 1,
                Name = "owner",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Male,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );
        _db.Insert(Model(STOCK, "model_a", "xxx\rx00\rx00", custom: false));
        _db.Insert(Model(OWN, $"room_{ROOM}", "00\r00", custom: true));
        _db.Insert(Model(BROKEN, "the_den", "0?\r00", custom: false));
        _db.Insert(Room(ROOM, STOCK));

        _models = new RoomModelProvider(_db, NullLogger<IRoomModelProvider>.Instance);
        _editor = new AdminRoomModelEditor(_db, _models, Options.Create(new AdminConfig()));
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task The_list_is_the_hotels_models_unless_asked_and_says_which_do_not_read()
    {
        var stock = await _editor.ListAsync(null, null, 1, null, null, Ct);

        stock.Total.Should().Be(2);
        stock
            .Models.Select(x => (x.Name, x.Width, x.Height, x.Tiles, x.Rooms, x.Error is null))
            .Should()
            .Equal(("model_a", 3, 3, 4, 1, true), ("the_den", 0, 0, 0, 0, false));

        (await _editor.ListAsync(null, AdminRoomModelEditor.KIND_OWN, 1, null, null, Ct))
            .Models.Select(x => x.Name)
            .Should()
            .Equal($"room_{ROOM}");
        (await _editor.ListAsync("den", AdminRoomModelEditor.KIND_ALL, 1, null, null, Ct))
            .Models.Select(x => x.Name)
            .Should()
            .Equal("the_den");
    }

    [Fact]
    public async Task A_saved_model_is_what_the_next_room_to_load_is_built_on()
    {
        await _models.ReloadAsync(Ct);

        var added = await _editor.SaveAsync(
            0,
            new RoomModelRequest("Model_New", "X0\n00\r\n00 \n\n", 1, 0, 2, null),
            Ct
        );

        var model = _models.GetModelById(added!.Value);

        (model.Name, model.Width, model.Height, model.DoorX, model.DoorRotation)
            .Should()
            .Be(("Model_New", 2, 3, 1, Rotation.East));
        (await _editor.GetAsync(added.Value, Ct))!.Model.Should().Be("x0\n00\n00");

        await _editor.SaveAsync(
            STOCK,
            new RoomModelRequest("model_a", "000\n000", 0, 0, 0, false),
            Ct
        );

        _models.GetModelById(STOCK).Height.Should().Be(2);

        await using var db = await _db.CreateDbContextAsync(Ct);
        var row = db.RoomModels.Single(x => x.Id == STOCK);

        (row.Model, row.Enabled, row.Custom).Should().Be(("000\r000", false, false));
        (await _editor.SaveAsync(404, new RoomModelRequest("gone", "0", 0, 0, 0, null), Ct))
            .Should()
            .BeNull();
    }

    [Theory]
    [InlineData("model_b", "0?\n00", 0, 0, 0, "does not read")]
    [InlineData("model_b", "", 0, 0, 0, "does not read")]
    [InlineData("model_b", "x0\n00", 0, 0, 0, "no open tile")]
    [InlineData("model_b", "00\n00", 2, 0, 0, "no open tile")]
    [InlineData("model_b", "00\n00", 0, 0, 8, "eight directions")]
    [InlineData("model b", "00\n00", 0, 0, 0, "needs a name")]
    [InlineData("", "00\n00", 0, 0, 0, "needs a name")]
    [InlineData("the_den", "00\n00", 0, 0, 0, "already")]
    [InlineData("room_77", "00\n00", 0, 0, 0, "own floor plan")]
    public async Task A_model_a_room_could_not_stand_on_is_refused_with_why(
        string name,
        string model,
        int doorX,
        int doorY,
        int doorRotation,
        string why
    )
    {
        var save = () =>
            _editor.SaveAsync(
                0,
                new RoomModelRequest(name, model, doorX, doorY, doorRotation, null),
                Ct
            );

        (await save.Should().ThrowAsync<ArgumentException>()).Which.Message.Should().Contain(why);

        await using var db = await _db.CreateDbContextAsync(Ct);

        db.RoomModels.Count().Should().Be(3);
    }

    [Fact]
    public async Task A_rooms_own_floor_plan_is_changed_in_the_room_not_here()
    {
        var save = () =>
            _editor.SaveAsync(OWN, new RoomModelRequest("renamed", "000\n000", 0, 0, 0, null), Ct);

        (await save.Should().ThrowAsync<ArgumentException>())
            .Which.Message.Should()
            .Contain("floor plan editor");
    }

    [Fact]
    public async Task A_model_rooms_are_built_on_stays_and_an_unused_one_leaves_the_cache_too()
    {
        await _models.ReloadAsync(Ct);

        var remove = () => _editor.DeleteAsync(STOCK, Ct);

        (await remove.Should().ThrowAsync<ArgumentException>())
            .Which.Message.Should()
            .Contain("A room is built on it");
        _models.GetModelById(STOCK).Name.Should().Be("model_a");

        (await _editor.DeleteAsync(OWN, Ct)).Should().BeTrue();
        (await _editor.DeleteAsync(OWN, Ct)).Should().BeFalse();
        _models.Invoking(x => x.GetModelById(OWN)).Should().Throw<RoomModelNotFoundException>();
    }

    [Fact]
    public async Task An_exported_file_is_taken_in_by_name_and_only_overwrites_when_told_to()
    {
        await _models.ReloadAsync(Ct);

        var file = await _editor.ExportAsync(Ct);

        file.Models.Select(x => (x.Name, x.Model))
            .Should()
            .Equal(("model_a", "xxx\nx00\nx00"), ("the_den", "0?\n00"));

        RoomModelRequest[] incoming =
        [
            new("model_a", "0000", 3, 0, 4, false),
            new("model_new", "00\n00", 0, 1, 2, null),
            new("model_new", "00\n00", 0, 1, 2, null),
            new("the_den", "0?\n00", 0, 0, 0, null),
            new($"room_{ROOM}", "00", 0, 0, 0, null),
        ];

        var kept = await _editor.ImportAsync(new RoomModelImportRequest(incoming, null), Ct);

        (kept.Added, kept.Updated, kept.Skipped).Should().Be((1, 0, 1));
        kept.Refused.Select(x => x.Name).Should().Equal("model_new", "the_den", $"room_{ROOM}");
        _models.GetModelById(STOCK).Width.Should().Be(3, "a model the hotel has is left alone");

        await using var db = await _db.CreateDbContextAsync(Ct);
        var added = db.RoomModels.Single(x => x.Name == "model_new");

        (added.Model, added.DoorY, added.Enabled, added.Custom)
            .Should()
            .Be(("00\r00", 1, true, false));
        _models.GetModelById(added.Id).Height.Should().Be(2, "rooms can be built on it at once");

        var written = await _editor.ImportAsync(new RoomModelImportRequest(incoming, true), Ct);

        (written.Added, written.Updated, written.Skipped).Should().Be((0, 2, 0));

        var changed = _models.GetModelById(STOCK);

        (changed.Width, changed.DoorX, changed.DoorRotation).Should().Be((4, 3, Rotation.South));
    }

    [Fact]
    public async Task A_file_with_nothing_or_too_much_in_it_is_refused_whole()
    {
        var editor = new AdminRoomModelEditor(
            _db,
            _models,
            Options.Create(new AdminConfig { RoomModelsImportMax = 1 })
        );
        RoomModelRequest model = new("model_x", "00", 0, 0, 0, null);

        var nothing = () => editor.ImportAsync(new RoomModelImportRequest(null, null), Ct);
        var tooMany = () =>
            editor.ImportAsync(
                new RoomModelImportRequest([model, model with { Name = "model_y" }], null),
                Ct
            );

        await nothing.Should().ThrowAsync<ArgumentException>();
        (await tooMany.Should().ThrowAsync<ArgumentException>())
            .Which.Message.Should()
            .Contain("1 at most");

        await using var db = await _db.CreateDbContextAsync(Ct);

        db.RoomModels.Count().Should().Be(3);
    }

    private static RoomModelEntity Model(int id, string name, string model, bool custom) =>
        new()
        {
            Id = id,
            Name = name,
            Model = model,
            DoorX = 1,
            DoorY = 1,
            DoorRotation = Rotation.South,
            Enabled = true,
            Custom = custom,
        };

    private static RoomEntity Room(int id, int model) =>
        new()
        {
            Id = id,
            Name = $"room {id}",
            PlayerEntityId = 1,
            RoomModelEntityId = model,
            DoorMode = RoomDoorModeType.Open,
            UsersNow = 0,
            PlayersMax = 25,
            WallHeight = -1,
            HideWalls = false,
            AllowBlocking = false,
            AllowPets = true,
            AllowPetsEat = true,
            ThicknessWall = RoomThicknessType.Normal,
            ThicknessFloor = RoomThicknessType.Normal,
            TradeType = RoomTradeModeType.Disabled,
            MuteType = ModSettingType.Owner,
            KickType = ModSettingType.Owner,
            BanType = ModSettingType.Owner,
            ChatFloodType = ChatFloodSensitivityType.Minimal,
            PlayerEntity = null!,
            RoomModelEntity = null!,
        };
}
