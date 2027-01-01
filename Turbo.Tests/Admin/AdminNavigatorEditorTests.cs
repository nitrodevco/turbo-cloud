using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Content;
using Turbo.Database.Entities.Navigator;
using Turbo.Database.Entities.Players;
using Turbo.Database.Entities.Room;
using Turbo.Navigator;
using Turbo.Navigator.Configuration;
using Turbo.Primitives.Navigator;
using Turbo.Primitives.Navigator.Enums;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// The navigator's categories edited in the panel: a change is what the running navigator lists
/// at once, a renamed or removed category's cached listings are dropped, and a category rooms are
/// still in can't be removed.
/// </summary>
public sealed class AdminNavigatorEditorTests : IDisposable
{
    private const int CATEGORY = 5;

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly NavigatorProvider _navigator;
    private readonly AdminNavigatorEditor _editor;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public AdminNavigatorEditorTests()
    {
        _db.Insert(
            new NavigatorFlatCategoryEntity
            {
                Id = CATEGORY,
                Name = "Chat",
                Visible = true,
                Automatic = false,
                StaffOnly = false,
                MinRank = 1,
                OrderNum = 0,
            }
        );
        _navigator = new NavigatorProvider(
            _db,
            Options.Create(new NavigatorConfig()),
            NullLogger<NavigatorProvider>.Instance
        );
        _editor = new AdminNavigatorEditor(
            _db,
            _navigator,
            _fakes.Create<IGrainFactory>(),
            NullLogger<AdminNavigatorEditor>.Instance
        );
    }

    public void Dispose()
    {
        _navigator.Dispose();
        _db.Dispose();
    }

    [Fact]
    public async Task A_category_added_or_renamed_is_what_the_navigator_lists_at_once()
    {
        await _navigator.ReloadAsync(Ct);

        var added = await _editor.SaveFlatCategoryAsync(
            0,
            new NavigatorFlatCategoryRequest("Games", true, true, 1, null, 2, null, null, null),
            Ct
        );

        _navigator
            .GetFlatCategories()
            .Should()
            .ContainSingle(x => x.Id == added)
            .Which.StaffOnly.Should()
            .BeTrue();

        await _editor.SaveFlatCategoryAsync(
            CATEGORY,
            new NavigatorFlatCategoryRequest(
                "Hangouts",
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null
            ),
            Ct
        );

        _navigator
            .GetFlatCategories()
            .Select(x => x.Name)
            .Should()
            .Contain("Hangouts")
            .And.NotContain("Chat");
        _fakes
            .Log.Of("PublishListingChangesAsync")
            .Select(x => (IReadOnlyCollection<string>)x.Args[0]!)
            .Should()
            .ContainSingle(x => x.Contains(NavigatorListingKeys.Category(CATEGORY)));
    }

    /// <summary>Habbo's own categories hold two pairs of one name, one of each hidden or automatic.</summary>
    [Fact]
    public async Task A_category_that_shares_its_name_can_be_changed_but_none_can_take_a_name_in_use()
    {
        _db.Insert(
            new NavigatorFlatCategoryEntity
            {
                Id = CATEGORY + 1,
                Name = "Chat",
                Visible = false,
                Automatic = false,
                StaffOnly = false,
                MinRank = 1,
                OrderNum = 1,
            }
        );

        await _editor.SaveFlatCategoryAsync(CATEGORY, Named("Chat", order: 7), Ct);

        _navigator.GetFlatCategories().Single(x => x.Id == CATEGORY).OrderNum.Should().Be(7);

        var added = await _editor.SaveFlatCategoryAsync(0, Named("Games", order: 2), Ct);

        await FluentActions
            .Awaiting(() => _editor.SaveFlatCategoryAsync(added, Named("Chat", order: 2), Ct))
            .Should()
            .ThrowAsync<ArgumentException>();
        await FluentActions
            .Awaiting(() => _editor.SaveFlatCategoryAsync(0, Named("Chat", order: 2), Ct))
            .Should()
            .ThrowAsync<ArgumentException>();

        static NavigatorFlatCategoryRequest Named(string name, int order) =>
            new(name, null, null, null, null, order, null, null, null);
    }

    [Fact]
    public async Task A_new_event_category_takes_the_number_it_asks_for_and_keeps_it()
    {
        // The client titles one by its number (navigator.searchcode.title.eventcategory__5).
        (await _editor.SaveEventCategoryAsync(0, new("Trading", null, 5), Ct)).Should().Be(5);

        var taken = () => _editor.SaveEventCategoryAsync(0, new("Games", null, 5), Ct);
        var moved = () => _editor.SaveEventCategoryAsync(5, new("Trading", null, 6), Ct);
        var none = () => _editor.SaveEventCategoryAsync(0, new("Games", null, 0), Ct);

        (await taken.Should().ThrowAsync<ArgumentException>()).WithMessage("*category 5 already*");
        (await moved.Should().ThrowAsync<ArgumentException>()).WithMessage("*keeps its number*");
        await none.Should().ThrowAsync<ArgumentException>();

        // Its own number is no change, a name is only staff's label for it, and one that asks
        // for no number takes the next free one.
        (await _editor.SaveEventCategoryAsync(5, new("Trading", false, 5), Ct)).Should().Be(5);
        (await _editor.SaveEventCategoryAsync(0, new("Trading", null), Ct)).Should().Be(6);

        var batch = await _editor.SaveEventCategoriesAsync(
            [new(0, new("Jobs", null, 10)), new(0, new("Friending", null, 10))],
            dryRun: false,
            Ct
        );

        batch.Select(x => (x.Id, x.Done)).Should().Equal((10, true), (0, false));
        (await _editor.GetAsync(Ct))
            .EventCategories.Select(x => (x.Id, x.Name, x.Visible))
            .Should()
            .BeEquivalentTo([(5, "Trading", false), (6, "Trading", true), (10, "Jobs", true)]);
    }

    [Fact]
    public async Task A_batch_of_tabs_saves_what_is_taken_and_a_dry_run_saves_nothing()
    {
        BatchSave<NavigatorContextRequest>[] batch =
        [
            new(0, new("hotel_view", null, 1)),
            new(0, new("hotel_view", null, 2)),
            new(0, new("my world", null, 3)),
            new(77, new("roomads_view", null, 4)),
            new(0, new("official_view", false, 0)),
        ];
        bool[] taken = [true, false, false, false, true];

        (await _editor.SaveContextsAsync(batch, dryRun: true, Ct))
            .Select(x => x.Done)
            .Should()
            .Equal(taken);
        (await _editor.GetAsync(Ct)).Contexts.Should().BeEmpty();

        var saved = await _editor.SaveContextsAsync(batch, dryRun: false, Ct);

        saved.Select(x => x.Done).Should().Equal(taken);
        saved[1].Refusal.Should().Contain("hotel_view already");
        saved[3].Refusal.Should().Contain("no tab 77");
        (await _editor.GetAsync(Ct))
            .Contexts.Select(x => (x.SearchCode, x.Visible, x.OrderNum))
            .Should()
            .Equal(("official_view", false, 0), ("hotel_view", true, 1));

        (bool Done, bool Gone)[] gone = [(true, false), (false, true)];

        (await _editor.DeleteContextsAsync([saved[0].Id, 77], dryRun: true, Ct))
            .Select(x => (x.Done, x.Gone))
            .Should()
            .Equal(gone);
        (await _editor.GetAsync(Ct)).Contexts.Should().HaveCount(2, "a dry run removes nothing");

        var removed = await _editor.DeleteContextsAsync([saved[0].Id, 77], dryRun: false, Ct);

        removed.Select(x => (x.Done, x.Gone)).Should().Equal(gone);
        (await _editor.GetAsync(Ct)).Contexts.Should().ContainSingle();
    }

    [Fact]
    public async Task A_category_rooms_are_in_is_kept_until_they_move()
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
        _db.Insert(
            new RoomModelEntity
            {
                Id = 1,
                Name = "model",
                Model = "00\r00",
                DoorX = 0,
                DoorY = 0,
                DoorRotation = Rotation.North,
                Enabled = true,
                Custom = false,
            }
        );
        _db.Insert(
            new RoomEntity
            {
                Id = 9,
                Name = "a room",
                PlayerEntityId = 1,
                RoomModelEntityId = 1,
                NavigatorCategoryEntityId = CATEGORY,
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
            }
        );

        (await _editor.GetAsync(Ct))
            .FlatCategories.Should()
            .ContainSingle()
            .Which.Rooms.Should()
            .Be(1);

        var remove = () => _editor.DeleteFlatCategoryAsync(CATEGORY, Ct);

        (await remove.Should().ThrowAsync<ArgumentException>()).WithMessage("1 rooms are in Chat*");
    }

    [Theory]
    [InlineData("")]
    [InlineData("Chat")]
    public async Task A_category_without_a_name_of_its_own_is_refused(string name)
    {
        var save = () =>
            _editor.SaveFlatCategoryAsync(
                0,
                new NavigatorFlatCategoryRequest(
                    name,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null
                ),
                Ct
            );

        await save.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Event_categories_and_tabs_are_added_hidden_and_removed()
    {
        await _navigator.ReloadAsync(Ct);

        var events = await _editor.SaveEventCategoryAsync(
            0,
            new NavigatorEventCategoryRequest("Parties", true),
            Ct
        );

        _navigator.GetEventCategories().Should().ContainSingle(x => x.Id == events);

        var tab = await _editor.SaveContextAsync(
            0,
            new NavigatorContextRequest("hotel_view", true, 0),
            Ct
        );

        (await _navigator.GetTopLevelContextsAsync())
            .Select(x => x.SearchCode)
            .Should()
            .Contain("hotel_view");

        await _editor.SaveContextAsync(
            tab,
            new NavigatorContextRequest("hotel_view", false, 0),
            Ct
        );

        (await _navigator.GetTopLevelContextsAsync())
            .Should()
            .BeEmpty("only visible tabs are loaded");

        (await _editor.DeleteEventCategoryAsync(events, Ct)).Should().BeTrue();
        _navigator.GetEventCategories().Should().BeEmpty();
    }
}
