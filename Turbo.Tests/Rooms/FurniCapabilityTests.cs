using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Outgoing.Notifications;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The room's own code asks a furni what it does, not which class it is: the tiles, placement,
/// posture and pickup each knew one built-in furni by name (the invisible click tile, the
/// stacking helper, the roller, the breeding nest, the wired variable box), so nothing else, a
/// plugin's furni included, could do what it did. Each furni here is none of those classes.
/// </summary>
public sealed class FurniCapabilityTests
{
    private const int OWNER = 1;
    private const int MEMBER = 6;
    private const int FURNI = 10;
    private const int OTHER = 11;

    private readonly WiredRoom _room = new(8, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RoomFurniModule Furni => _room.Harness.Module<RoomFurniModule>();

    [Fact]
    public async Task A_furni_that_listens_for_tile_clicks_hears_a_click_on_its_tile()
    {
        AddFurni(2, 2, logic => logic.ListensForClicks = true);
        var heard = new ClickListener();
        using var listening = _room.Harness.EventListeners.Register([heard]);

        await _room.Harness.Room.ClickTileAsync(As(OWNER), 2, 2, Ct);

        _room
            .TileFlags()[_room.Map.ToIdx(2, 2)]
            .Has(RoomTileFlags.TileClickListener)
            .Should()
            .BeTrue();
        heard.FurniIds.Should().Equal((RoomObjectId)FURNI);
    }

    [Fact]
    public void A_furni_that_sets_its_tiles_height_decides_it_over_a_taller_one()
    {
        _room.AddFloorItem(OTHER, 2, 2);
        AddFurni(2, 2, logic =>
        {
            logic.SetsHeight = true;
            logic.StackHeight = Altitude.FromInt(25);
        });

        _room.Map.GetTileHeight(_room.Map.ToIdx(2, 2)).Should().Be(Altitude.FromInt(25));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_furni_decides_what_may_go_on_top_of_it(bool takesIt)
    {
        AddFurni(2, 2, logic => logic.TakesOnTop = takesIt);
        var other = _room.AddFloorItem(OTHER, 4, 4);

        Furni.CanPlaceFloorItem(other.ObjectId, 2, 2, other.Rotation).Should().Be(takesIt);
    }

    [Fact]
    public async Task A_furni_that_keeps_an_avatar_lying_keeps_it_lying_where_nobody_can_lie()
    {
        var keeps = AddFurni(2, 2);
        var avatar = _room.Enter(1, 2, 2);
        avatar.Lay(true);

        keeps.KeepsLyingDown = true;
        await _room.Map.InvokeAvatarAsync(avatar, Ct);

        avatar.HasStatus(AvatarStatusType.Lay).Should().BeTrue();

        keeps.KeepsLyingDown = false;
        await _room.Map.InvokeAvatarAsync(avatar, Ct);

        avatar.HasStatus(AvatarStatusType.Lay).Should().BeFalse();
    }

    [Fact]
    public async Task A_pickup_limit_refuses_with_its_own_message_and_ejecting_leaves_the_furni()
    {
        _room.AddFloorItem(FURNI, 2, 2);
        _room.AddFloorItem(OTHER, 3, 3);
        Furni.RegisterPickupLimit(new RefusesOne((RoomObjectId)FURNI, "${test.not_yours}"));

        (await _room.Harness.Room.RemoveItemByIdAsync(As(OWNER), FURNI, true, Ct))
            .Should()
            .BeFalse();

        _room.Harness.State.ItemsById.ContainsKey((RoomObjectId)FURNI).Should().BeTrue();
        _room
            .Harness.Fakes.SentToPlayer<NotificationDialogMessageComposer>(OWNER)
            .Should()
            .ContainSingle()
            .Which.Should()
            .Match<NotificationDialogMessageComposer>(n =>
                n.NotificationType == "furni_placement_error"
                && n.Parameters["message"] == "${test.not_yours}"
            );

        foreach (var id in new[] { FURNI, OTHER })
            _room.FloorItem(id).SetOwnerId(MEMBER);

        (await _room.Harness.Module<RoomActionModule>().EjectAllAsync(As(OWNER), Ct))
            .Should()
            .Be(1);

        _room.Harness.State.ItemsById.ContainsKey((RoomObjectId)FURNI).Should().BeTrue();
        _room.Harness.State.ItemsById.ContainsKey((RoomObjectId)OTHER).Should().BeFalse();
    }

    private TestLogic AddFurni(int x, int y, Action<TestLogic>? setUp = null)
    {
        TestLogic? logic = null;

        _room.AddFloorItem(
            FURNI,
            x,
            y,
            "test_capable",
            canLay: false,
            createLogic: (factory, ctx) =>
            {
                logic = new TestLogic(factory, ctx);
                setUp?.Invoke(logic);

                return logic;
            }
        );

        return logic!;
    }

    private static ActionContext As(int playerId) =>
        ActionContext.CreateForPlayer((PlayerId)playerId, (RoomId)1);

    /// <summary>A furni of no built-in kind that says what it does as each test asks.</summary>
    private sealed class TestLogic(IStuffDataFactory stuffData, IRoomFloorItemContext ctx)
        : FurnitureFloorLogic(stuffData, ctx)
    {
        public bool ListensForClicks { get; set; }
        public bool SetsHeight { get; set; }
        public bool TakesOnTop { get; set; } = true;
        public bool KeepsLyingDown { get; set; }
        public Altitude? StackHeight { get; set; }

        public override bool ListensForTileClicks() => ListensForClicks;

        public override bool SetsTileHeight() => SetsHeight;

        public override bool CanStackItem(IRoomFloorItem item) => TakesOnTop;

        public override bool KeepsLying(IRoomAvatar avatar) => KeepsLyingDown;

        public override Altitude GetStackHeight() => StackHeight ?? base.GetStackHeight();
    }

    /// <summary>A limit of no built-in system: one furni nobody may pick up.</summary>
    private sealed class RefusesOne(RoomObjectId itemId, string message) : IRoomPickupLimit
    {
        public Task<string?> GetPickUpRefusalAsync(ActionContext ctx, IRoomItem item) =>
            Task.FromResult(item.ObjectId == itemId ? message : null);
    }

    private sealed class ClickListener : IRoomEventListener
    {
        public List<RoomObjectId> FurniIds { get; } = [];

        public Task OnRoomEventAsync(RoomEvent evt, CancellationToken ct)
        {
            if (evt is PlayerClickedTileEvent click)
                FurniIds.Add(click.FurniId);

            return Task.CompletedTask;
        }
    }
}
