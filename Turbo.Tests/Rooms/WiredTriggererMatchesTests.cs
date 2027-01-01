using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Avatars.Bot;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// "Triggerer matches" with the user types its editor saves (<c>wiredfurni.params.usertype.1</c> /
/// <c>.2</c> / <c>.4</c>: 1 Habbo, 2 pet, 4 bot), checked on what triggered the stack. Official
/// with a bot triggerer (client capture 2026-10-25, wlab13, condition.26.B2-B2c): 4 and 5 pass,
/// 1, 2 and 3 fail; the name matches case ignored ("frank" = Frank, "Robbie" fails). With a Habbo
/// triggerer (qlab-ctx29 r1, 2026-12-21) 1 and 0 passed and 2, 3, 5 and 8 failed: the number is one
/// kind held within 1 to 4, as on Users By Type, and 3 names none.
/// </summary>
public sealed class WiredTriggererMatchesTests
{
    private const int BOX = 2;
    private const int PLAYER = 5;
    private const int BOT = 9;

    private readonly WiredRoom _room = new(8, 8);
    private WiredConditionExecutorMatches _condition = null!;

    public WiredTriggererMatchesTests()
    {
        _room.Enter(PLAYER, 1, 1);

        var bot = new RoomBotAvatar
        {
            ObjectId = BOT,
            BotId = BOT,
            OwnerId = 1,
            OwnerName = "owner",
            RoomId = 1,
            Skills = [],
        };
        bot.SetName("Frank");
        bot.SetPosition(2, 2);
        _room.Harness.State.AvatarsByObjectId[BOT] = bot;
    }

    [Theory]
    [InlineData(PLAYER, 1, true)]
    [InlineData(PLAYER, 4, false)]
    [InlineData(PLAYER, 0, true)]
    [InlineData(PLAYER, 2, false)]
    [InlineData(PLAYER, 3, false)]
    [InlineData(PLAYER, 5, false)]
    [InlineData(BOT, 4, true)]
    [InlineData(BOT, 2, false)]
    [InlineData(BOT, 1, false)]
    [InlineData(BOT, 5, true)]
    [InlineData(BOT, 3, false)]
    [InlineData(BOT, 4, true, "Frank")]
    [InlineData(BOT, 4, true, "frank")]
    [InlineData(BOT, 4, false, "Robbie")]
    public async Task The_triggerer_matches_the_user_types_ticked(
        int triggerer,
        int mask,
        bool holds,
        string name = ""
    )
    {
        _condition = _room.AddBox<WiredConditionExecutorMatches>(
            BOX,
            0,
            0,
            "wf_cnd_triggerer_match"
        );
        (
            await _room.SaveAsync<UpdateConditionMessage>(
                BOX,
                intParams: [mask],
                stringParam: name,
                playerSources:
                [
                    [WiredPlayerSourceType.TriggeredUser],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();

        var ctx = new WiredProcessingContext(_room.Harness.Room)
        {
            Event = new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = Turbo.Primitives.Action.ActionContext.CreateForSystem(1),
                StackIds = [],
            },
            Stack = _room.Harness.Fakes.Create<IWiredStack>(),
        };
        ctx.Selected.SelectedAvatarIds.Add(triggerer);

        _condition.Evaluate(ctx).Should().Be(holds);
    }

    /// <summary>qlab-ctx29 r1: the editor opened 0 as 1, 5 and 8 as 4, and 2 and 3 as sent.</summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(5, 4)]
    [InlineData(8, 4)]
    public async Task A_user_type_is_held_within_one_to_four(int sent, int stored)
    {
        _condition = _room.AddBox<WiredConditionExecutorMatches>(
            BOX,
            0,
            0,
            "wf_cnd_triggerer_match"
        );

        (
            await _room.SaveAsync<UpdateConditionMessage>(
                BOX,
                intParams: [sent],
                playerSources:
                [
                    [WiredPlayerSourceType.TriggeredUser],
                ],
                definitionSpecifics: [0]
            )
        )
            .Should()
            .BeTrue();

        _condition.GetSnapshot().IntParams.Should().Equal(stored);
    }
}
