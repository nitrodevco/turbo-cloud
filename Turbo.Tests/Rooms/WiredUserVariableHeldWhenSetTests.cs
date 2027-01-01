using FluentAssertions;
using Turbo.Primitives.Messages.Outgoing.Room.Action;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Variables;
using Turbo.Rooms.Wired.Variables.User;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A user variable that is not "always available" is held only while there is something behind
/// it. <c>@effect</c> and <c>@dance</c> answered 0, <c>@sign</c> -1 and
/// <c>@room_entry.teleport_id</c> 0 for an avatar with none, so the wired menu listed all four on
/// every user. <c>@wired_effect</c> is the always available one: every avatar holds it, at 0,
/// and writing it shows an effect that is kept on the avatar only.
/// </summary>
public sealed class WiredUserVariableHeldWhenSetTests
{
    private const int PLAYER_INDEX = 5;
    private const int WORN = 7;
    private const int WIRED = 116;

    private readonly WiredRoom _room = new(8, 8);
    private readonly RoomPlayerAvatar _avatar;

    public WiredUserVariableHeldWhenSetTests() => _avatar = _room.Enter(PLAYER_INDEX, 1, 1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Effect_is_held_only_while_an_effect_is_worn()
    {
        var effect = new UserEffectVariable(_room.Harness.Room);

        Read(effect).Should().BeNull();

        _avatar.SetEffect(WORN);

        Read(effect).Should().Be(WORN);
    }

    [Fact]
    public void Dance_is_held_only_while_dancing()
    {
        var dance = new UserDanceVariable(_room.Harness.Room);

        Read(dance).Should().BeNull();

        _avatar.SetDance(AvatarDanceType.PogoMogo);

        Read(dance).Should().Be((int)AvatarDanceType.PogoMogo);
    }

    [Fact]
    public void Sign_is_held_only_while_a_sign_is_up_and_zero_is_a_sign()
    {
        var sign = new UserSignVariable(_room.Harness.Room);

        Read(sign).Should().BeNull();

        _avatar.AddStatus(AvatarStatusType.Sign, "0");

        Read(sign).Should().Be(0);
    }

    [Fact]
    public void The_entry_teleport_id_is_held_only_by_a_player_a_furni_sent()
    {
        var teleportId = new UserRoomEntryTeleportIdVariable(_room.Harness.Room);

        Read(teleportId).Should().BeNull();

        _avatar.SetRoomEntry(
            new RoomEntrySnapshot { Method = RoomEntryMethodType.Teleport, TeleportId = 42 }
        );

        Read(teleportId).Should().Be(42);
    }

    [Fact]
    public void Nobody_holds_is_camera_controlled_and_it_carries_no_value()
    {
        var camera = new UserIsCameraControlledVariable(_room.Harness.Room);

        camera.GetVarSnapshot().Flags.Should().Be(WiredVariableFlags.None);
        Read(camera).Should().BeNull();
    }

    [Fact]
    public void Wired_effect_is_always_held_at_zero_writable_and_labelled()
    {
        var wiredEffect = new UserWiredEffectVariable(_room.Harness.Room);

        wiredEffect
            .GetVarSnapshot()
            .Flags.Should()
            .Be(
                WiredVariableFlags.HasValue
                    | WiredVariableFlags.CanWriteValue
                    | WiredVariableFlags.AlwaysAvailable
                    | WiredVariableFlags.HasTextConnector
            );
        Read(wiredEffect).Should().Be(0);
    }

    [Fact]
    public async Task Writing_wired_effect_shows_it_over_the_worn_effect_and_zero_takes_it_off()
    {
        var wiredEffect = new UserWiredEffectVariable(_room.Harness.Room);
        var effect = new UserEffectVariable(_room.Harness.Room);
        _avatar.SetEffect(WORN);

        (await WriteAsync(wiredEffect, WIRED)).Should().BeTrue();

        Read(wiredEffect).Should().Be(WIRED);
        Read(effect).Should().Be(WIRED, "it is the effect the room is shown");
        _avatar.EffectId.Should().Be(WORN, "the worn effect is covered, not replaced");
        _avatar.GetSnapshot().EffectId.Should().Be(WIRED, "a player arriving later is shown it");

        (await WriteAsync(wiredEffect, 0)).Should().BeTrue();

        Read(wiredEffect).Should().Be(0);
        _room
            .Harness.Fakes.SentToRoom<AvatarEffectMessageComposer>()
            .Select(x => (x.ObjectId.Value, x.EffectId))
            .Should()
            .Equal((PLAYER_INDEX, WIRED), (PLAYER_INDEX, WORN));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public async Task An_effect_id_outside_the_hotels_range_is_refused(int effectId)
    {
        var wiredEffect = new UserWiredEffectVariable(_room.Harness.Room);

        (await WriteAsync(wiredEffect, effectId)).Should().BeFalse();

        Read(wiredEffect).Should().Be(0);
        _room.Harness.Fakes.SentToRoom<AvatarEffectMessageComposer>().Should().BeEmpty();
    }

    private static WiredVariableKey KeyOf(WiredInternalVariable variable) =>
        new(variable.GetVarSnapshot().VariableId, WiredVariableTargetType.User, PLAYER_INDEX);

    /// <summary>The value the avatar holds, null when it does not hold the variable.</summary>
    private static long? Read(WiredInternalVariable variable) =>
        variable.TryGetValue(KeyOf(variable), out var value) ? value.Value : null;

    private Task<bool> WriteAsync(WiredInternalVariable variable, int value) =>
        variable.SetValueAsync(
            new WiredExecutionContext(_room.Harness.Room) { CancellationToken = Ct },
            KeyOf(variable),
            new WiredVariableValue(value)
        );
}
