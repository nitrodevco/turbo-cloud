using FluentAssertions;
using Turbo.Primitives.Achievements.Enums;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Messages.Outgoing.Game.Lobby;
using Turbo.Primitives.Rooms.Object;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Protocol;

/// <summary>
/// The achievement resolution packets in the order the AS3 reads and writes them:
/// <c>AchievementResolutionsMessageEvent</c>, <c>AchievementResolutionProgressMessageEvent</c>,
/// <c>AchievementResolutionCompletedMessageEvent</c>, and the two composers a furni's windows send.
/// </summary>
public sealed class AchievementResolutionPacketTests
{
    private const int ROOM = 7;

    [Fact]
    public void The_offer_is_the_furni_its_achievements_and_the_seconds_left()
    {
        var reply = PacketHarness.Encode(
            new AchievementResolutionsMessageComposer
            {
                ObjectId = 90,
                Achievements =
                [
                    new()
                    {
                        AchievementId = 5,
                        Level = 2,
                        BadgeCode = "ACH_RoomEntry3",
                        RequiredLevel = 3,
                        State = ResolutionChoiceState.InProgress,
                    },
                ],
                SecondsLeft = 3600,
            }
        );

        reply.PopInt().Should().Be(90);
        reply.PopInt().Should().Be(1);
        reply.PopInt().Should().Be(5);
        reply.PopInt().Should().Be(2);
        reply.PopString().Should().Be("ACH_RoomEntry3");
        reply.PopInt().Should().Be(3);
        reply.PopInt().Should().Be(2);
        reply.PopInt().Should().Be(3600);
        reply.End.Should().BeTrue();
    }

    [Fact]
    public void Progress_is_the_furni_achievement_badge_numbers_and_the_seconds_left()
    {
        var reply = PacketHarness.Encode(
            new AchievementResolutionProgressMessageComposer
            {
                ObjectId = 90,
                AchievementId = 5,
                BadgeCode = "ACH_RoomEntry3",
                Progress = 12,
                Total = 20,
                SecondsLeft = 60,
            }
        );

        reply.PopInt().Should().Be(90);
        reply.PopInt().Should().Be(5);
        reply.PopString().Should().Be("ACH_RoomEntry3");
        reply.PopInt().Should().Be(12);
        reply.PopInt().Should().Be(20);
        reply.PopInt().Should().Be(60);
        reply.End.Should().BeTrue();
    }

    [Fact]
    public void Completion_is_the_furnis_class_name_and_the_badge()
    {
        var reply = PacketHarness.Encode(
            new AchievementResolutionCompletedMessageComposer
            {
                FurniName = "ny2013_res",
                BadgeCode = "ACH_RoomEntry3",
            }
        );

        reply.PopString().Should().Be("ny2013_res");
        reply.PopString().Should().Be("ACH_RoomEntry3");
        reply.End.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public async Task Opening_and_picking_reach_the_furni(int achievementId)
    {
        var harness = new PacketHarness();

        await harness.SendAsync(
            PacketHarness.Incoming("GetResolutionAchievementsMessageEvent"),
            PacketHarness.Payload(w => w.Int(90).Int(achievementId)),
            roomId: ROOM
        );

        Asked(harness)
            .Should()
            .Be(
                ((RoomObjectId)90, new OpenResolutionInteraction { AchievementId = achievementId })
            );
    }

    [Fact]
    public async Task Resetting_reaches_the_furni()
    {
        var harness = new PacketHarness();

        await harness.SendAsync(
            PacketHarness.Incoming("ResetResolutionAchievementMessageEvent"),
            PacketHarness.Payload(w => w.Int(90)),
            roomId: ROOM
        );

        Asked(harness).Should().Be(((RoomObjectId)90, new ResetResolutionInteraction()));
    }

    private static (RoomObjectId, FurnitureInteraction) Asked(PacketHarness harness)
    {
        var args = harness
            .Fakes.Log.Calls.Select(call => call.Args)
            .Single(args => args.OfType<FurnitureInteraction>().Any());

        return (args.OfType<RoomObjectId>().Single(), args.OfType<FurnitureInteraction>().Single());
    }
}
