using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Bot Reached User and Bot Reached Furni keep the bot name their editor takes: 32 characters
/// (habbo-js triggerconfs <c>BotAvatarReached</c> and <c>ObfDefaultTriggerConf_Er</c>:
/// <c>TextInputParam("", 32, ...)</c>). Ours kept up to the hotel's 2000.
/// </summary>
public sealed class WiredBotTriggerNameTests
{
    private readonly WiredRoom _room = new(8, 8);

    [Fact]
    public Task Bot_reached_user_keeps_32_characters() =>
        KeepsTheEditorsNameAsync(
            _room.AddBox<WiredTriggerBotReachesHabbo>(1, 0, 0, "wf_trg_bot_reached_avtr")
        );

    [Fact]
    public Task Bot_reached_furni_keeps_32_characters() =>
        KeepsTheEditorsNameAsync(
            _room.AddBox<WiredTriggerBotReachesItem>(1, 0, 0, "wf_trg_bot_reached_stf")
        );

    private async Task KeepsTheEditorsNameAsync(FurnitureWiredTriggerLogic trigger)
    {
        var name = new string('b', 32);

        (await _room.SaveAsync<UpdateTriggerMessage>(1, stringParam: name + "x")).Should().BeTrue();

        trigger.GetSnapshot().StringParam.Should().Be(name);
    }
}
