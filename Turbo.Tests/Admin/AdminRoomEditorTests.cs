using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Configuration;
using Turbo.Admin.Rooms;
using Turbo.Database.Entities.Navigator;
using Turbo.Database.Entities.Players;
using Turbo.Database.Entities.Room;
using Turbo.Navigator;
using Turbo.Primitives.Action;
using Turbo.Primitives.Navigator;
using Turbo.Primitives.Navigator.Enums;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Snapshots.Settings;
using Turbo.Primitives.Texts;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// Saving a room's settings from the panel: through the room grain's own save, as the staff
/// member, after the two checks the game's packet handler makes first (the category, and a
/// password door's password the panel never sees). The same save sets the staff pick and the
/// Public tab category the room is listed in, each with its own permission.
/// </summary>
public sealed class AdminRoomEditorTests : IDisposable
{
    private const int OWNER = 1;
    private const int ROOM = 10;
    private const int STAFF_CATEGORY = 7;
    private const int GAMES = 21;
    private const int HANGOUTS = 22;
    private const int EVENTS = 23;
    private const int STAFF_PICKS = 24;

    private static readonly PlayerId STAFF = new(50);

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private RoomSettingsSaveResultSnapshot _answer = RoomSettingsSaveResultSnapshot.Success;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public AdminRoomEditorTests()
    {
        _db.Insert(
            new PlayerEntity
            {
                Id = OWNER,
                Name = "alice",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Female,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );
        _db.Insert(
            new RoomModelEntity
            {
                Id = 1,
                Name = "model_a",
                Model = "00\r00",
                DoorX = 0,
                DoorY = 0,
                DoorRotation = Rotation.North,
                Enabled = true,
                Custom = false,
            }
        );
        _db.Insert(
            new NavigatorFlatCategoryEntity
            {
                Id = STAFF_CATEGORY,
                Name = "Staff rooms",
                Visible = true,
                Automatic = false,
                StaffOnly = true,
                MinRank = 7,
                OrderNum = 1,
            }
        );
        _db.Insert(
            new RoomEntity
            {
                Id = ROOM,
                Name = "Alice's Cafe",
                PlayerEntityId = OWNER,
                RoomModelEntityId = 1,
                DoorMode = RoomDoorModeType.Password,
                Password = "secret",
                UsersNow = 0,
                PlayersMax = 25,
                WallHeight = -1,
                HideWalls = false,
                ThicknessWall = RoomThicknessType.Normal,
                ThicknessFloor = RoomThicknessType.Normal,
                AllowBlocking = true,
                AllowPets = true,
                AllowPetsEat = true,
                TradeType = RoomTradeModeType.Disabled,
                MuteType = ModSettingType.Owner,
                KickType = ModSettingType.Owner,
                BanType = ModSettingType.Owner,
                ChatFloodType = ChatFloodSensitivityType.Minimal,
                LastActive = DateTime.UtcNow,
                PlayerEntity = null!,
                RoomModelEntity = null!,
            }
        );

        _db.Insert(Public(GAMES, "Games", 0));
        _db.Insert(Public(HANGOUTS, "Hangouts", 1));
        _db.Insert(Public(EVENTS, "Events", 2));
        var picks = Public(STAFF_PICKS, "", 3);
        picks.Kind = NavigatorPublicCategoryKind.StaffPicks;
        _db.Insert(picks);

        _fakes.Handlers["SaveRoomSettingsAsync"] = _ => Task.FromResult(_answer);
    }

    public void Dispose()
    {
        _db.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task TheSaveGoesThroughTheRoomItself_AsTheStaffMember()
    {
        var result = await Editor()
            .SaveSettingsAsync(STAFF, ROOM, Request() with { Name = "Cafe" }, true, true, Ct);

        result.Outcome.Should().Be(AdminRoomSaveOutcome.Saved);
        var (ctx, settings) = Saved();
        // The room checks the staff member owns it or holds room.control.any, as in the hotel.
        ctx.Origin.Should().Be(ActionOrigin.Player);
        ctx.PlayerId.Should().Be(STAFF);
        settings.Name.Should().Be("Cafe");
        settings.DoorMode.Should().Be((int)RoomDoorModeType.Open);
        settings.WhoCanKick.Should().Be(ModSettingType.Rights);
        settings.WallThickness.Should().Be(RoomThicknessType.Thin);
    }

    [Fact]
    public async Task APasswordDoor_KeepsItsPassword_WhenNoneIsTyped()
    {
        await Editor()
            .SaveSettingsAsync(
                STAFF,
                ROOM,
                Request() with
                {
                    DoorMode = "Password",
                    Password = "",
                },
                true,
                true,
                Ct
            );

        Saved().Settings.Password.Should().Be("secret");
    }

    [Fact]
    public async Task ATypedPassword_ReplacesTheOldOne()
    {
        await Editor()
            .SaveSettingsAsync(
                STAFF,
                ROOM,
                Request() with
                {
                    DoorMode = "Password",
                    Password = "new one",
                },
                true,
                true,
                Ct
            );

        Saved().Settings.Password.Should().Be("new one");
    }

    [Fact]
    public async Task StaffMayUseAStaffOnlyCategory_ButNotOneThatDoesNotExist()
    {
        (
            await Editor()
                .SaveSettingsAsync(
                    STAFF,
                    ROOM,
                    Request() with
                    {
                        CategoryId = STAFF_CATEGORY,
                    },
                    true,
                    true,
                    Ct
                )
        )
            .Outcome.Should()
            .Be(AdminRoomSaveOutcome.Saved);

        var missing = await Editor()
            .SaveSettingsAsync(STAFF, ROOM, Request() with { CategoryId = 99 }, true, true, Ct);

        missing.Outcome.Should().Be(AdminRoomSaveOutcome.Invalid);
        missing.Message.Should().Contain("99");
        SaveCalls().Should().HaveCount(1, "the room is not asked to save an unknown category");
    }

    [Fact]
    public async Task AValueTheRoomDoesNotKnow_IsRefusedBeforeTheRoomIsAsked()
    {
        var result = await Editor()
            .SaveSettingsAsync(
                STAFF,
                ROOM,
                Request() with
                {
                    WhoCanBan = "Everybody",
                },
                true,
                true,
                Ct
            );

        result.Outcome.Should().Be(AdminRoomSaveOutcome.Invalid);
        SaveCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task TheRoomsOwnRefusals_AreExplained()
    {
        _answer = RoomSettingsSaveResultSnapshot.Failed(
            RoomSettingsSaveErrorType.TagTooLong,
            "averyveryverylongtagindeed"
        );

        var result = await Editor().SaveSettingsAsync(STAFF, ROOM, Request(), true, true, Ct);

        result.Outcome.Should().Be(AdminRoomSaveOutcome.Invalid);
        result.Message.Should().Contain("averyveryverylongtagindeed");
    }

    [Fact]
    public async Task AnUnknownRoom_IsNotFound()
    {
        (await Editor().SaveSettingsAsync(STAFF, 999, Request(), true, true, Ct))
            .Outcome.Should()
            .Be(AdminRoomSaveOutcome.NotFound);
        SaveCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task APublicTabCategory_ListsTheRoomThere_AnotherMovesIt_And0TakesItOut()
    {
        (await SaveAsync(Request() with { PublicCategoryId = GAMES }))
            .Outcome.Should()
            .Be(AdminRoomSaveOutcome.Saved);
        (await ListedInAsync()).Should().Equal(GAMES);
        await using (var db = await _db.CreateDbContextAsync(Ct))
            (await db.NavigatorPublicRooms.SingleAsync(Ct))
                .AddedBy.Should()
                .Be(STAFF.Value, "the staff member who listed it is named");

        await SaveAsync(Request() with { PublicCategoryId = HANGOUTS });
        (await ListedInAsync()).Should().Equal(HANGOUTS);

        // The same category again, or none named, leaves the listing as it is.
        await SaveAsync(Request() with { PublicCategoryId = HANGOUTS });
        await SaveAsync(Request());
        (await ListedInAsync()).Should().Equal(HANGOUTS);

        await SaveAsync(Request() with { PublicCategoryId = 0 });
        (await ListedInAsync()).Should().BeEmpty();
        SaveCalls().Should().HaveCount(5, "each is a settings save as well");
    }

    [Fact]
    public async Task ARoomInSeveralPublicCategories_MovesOnlyTheOneItsPageShows()
    {
        await using (var db = await _db.CreateDbContextAsync(Ct))
        {
            db.NavigatorPublicRooms.AddRange(
                new NavigatorPublicRoomEntity { CategoryEntityId = GAMES, RoomEntityId = ROOM },
                new NavigatorPublicRoomEntity { CategoryEntityId = HANGOUTS, RoomEntityId = ROOM }
            );
            await db.SaveChangesAsync(Ct);
        }

        // The page shows the first in the tab's order, Games: that listing moves to Events.
        await SaveAsync(Request() with { PublicCategoryId = EVENTS });

        (await ListedInAsync()).Should().Equal(HANGOUTS, EVENTS);
    }

    [Fact]
    public async Task WithoutThePublicTabPermission_AChangeIsRefused_AndNothingIsSaved()
    {
        var refused = await SaveAsync(
            Request() with
            {
                Name = "Cafe",
                PublicCategoryId = GAMES,
            },
            publicTab: false
        );

        refused.Outcome.Should().Be(AdminRoomSaveOutcome.Forbidden);
        SaveCalls().Should().BeEmpty("the settings are not saved without the listing");
        (await ListedInAsync()).Should().BeEmpty();

        // Naming where the room is already listed (nowhere) changes nothing, so needs nothing.
        (await SaveAsync(Request() with { PublicCategoryId = 0 }, publicTab: false))
            .Outcome.Should()
            .Be(AdminRoomSaveOutcome.Saved);
    }

    [Fact]
    public async Task TheStaffPicksBlock_OrAPublicCategoryThatDoesNotExist_IsRefused_BeforeTheRoomIsAsked()
    {
        foreach (var id in new[] { STAFF_PICKS, 99 })
        {
            var result = await SaveAsync(Request() with { PublicCategoryId = id });

            result.Outcome.Should().Be(AdminRoomSaveOutcome.Invalid);
            result.Message.Should().Contain(id.ToString());
        }

        SaveCalls().Should().BeEmpty();
        (await ListedInAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task TheStaffPick_IsSetThroughTheRoom_WhenItChanges_WithItsPermission()
    {
        (await SaveAsync(Request() with { StaffPick = true }, staffPick: false))
            .Outcome.Should()
            .Be(AdminRoomSaveOutcome.Forbidden);
        SaveCalls().Should().BeEmpty();
        StaffPickCalls().Should().BeEmpty();

        (await SaveAsync(Request() with { StaffPick = true }))
            .Outcome.Should()
            .Be(AdminRoomSaveOutcome.Saved);
        StaffPickCalls().Should().ContainSingle().Which.Args[0].Should().Be(true);

        // As saved (the room is no staff pick in its row): nothing to set, nothing needed.
        (await SaveAsync(Request() with { StaffPick = false }, staffPick: false))
            .Outcome.Should()
            .Be(AdminRoomSaveOutcome.Saved);
        StaffPickCalls().Should().ContainSingle();
    }

    [Fact]
    public async Task WhatTheRoomRefuses_LeavesTheStaffPickAndThePublicTabAsTheyWere()
    {
        _answer = RoomSettingsSaveResultSnapshot.Failed(RoomSettingsSaveErrorType.NameRequired);

        var result = await SaveAsync(Request() with { StaffPick = true, PublicCategoryId = GAMES });

        result.Outcome.Should().Be(AdminRoomSaveOutcome.Invalid);
        StaffPickCalls().Should().BeEmpty();
        (await ListedInAsync()).Should().BeEmpty();
    }

    private AdminRoomEditor Editor()
    {
        var grains = _fakes.Create<IGrainFactory>();

        return new(
            _db,
            grains,
            new AdminRoomQueries(
                _db,
                grains,
                Options.Create(new AdminConfig()),
                TimeProvider.System,
                _fakes.Create<IHotelTextProvider>()
            ),
            new PublicRoomEditor(_db, grains, NullLogger<IPublicRoomEditor>.Instance)
        );
    }

    private Task<AdminRoomSaveResult> SaveAsync(
        RoomSettingsRequest request,
        bool staffPick = true,
        bool publicTab = true
    ) => Editor().SaveSettingsAsync(STAFF, ROOM, request, staffPick, publicTab, Ct);

    /// <summary>The Public tab categories the room is in, in the tab's order.</summary>
    private async Task<List<int>> ListedInAsync()
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        return await db
            .NavigatorPublicRooms.Where(x => x.RoomEntityId == ROOM)
            .OrderBy(x => x.CategoryEntity.OrderNum)
            .Select(x => x.CategoryEntityId)
            .ToListAsync(Ct);
    }

    private IEnumerable<FakeCall> StaffPickCalls() =>
        _fakes.Log.On<IRoomGrain>().Where(x => x.Method == "SetStaffPickAsync");

    private static NavigatorPublicCategoryEntity Public(int id, string name, int order) =>
        new()
        {
            Id = id,
            Name = name,
            OrderNum = order,
            Kind = NavigatorPublicCategoryKind.Manual,
        };

    private IEnumerable<FakeCall> SaveCalls() =>
        _fakes.Log.On<IRoomGrain>().Where(x => x.Method == "SaveRoomSettingsAsync");

    private (ActionContext Context, RoomSettingsUpdateSnapshot Settings) Saved()
    {
        var call = SaveCalls().Last();

        return ((ActionContext)call.Args[0]!, (RoomSettingsUpdateSnapshot)call.Args[1]!);
    }

    private static RoomSettingsRequest Request() =>
        new(
            Name: "Alice's Cafe",
            Description: "",
            DoorMode: "Open",
            Password: null,
            MaxPlayers: 25,
            CategoryId: null,
            Tags: ["cafe"],
            TradeMode: "Disabled",
            AllowPets: true,
            AllowPetsEat: true,
            AllowWalkThrough: true,
            HideWalls: false,
            WallThickness: "Thin",
            FloorThickness: "Normal",
            WhoCanMute: "Owner",
            WhoCanKick: "Rights",
            WhoCanBan: "Owner",
            ChatFloodProtection: "Normal",
            LeaveOnDoorTile: false,
            IdleSleepEnabled: false,
            IdleSleepTimeoutSeconds: 0,
            IdleAutokickEnabled: false,
            IdleAutokickTimeoutSeconds: 0,
            MuteAllPets: false
        );
}
