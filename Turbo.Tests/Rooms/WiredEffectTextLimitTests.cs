using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// An effect keeps the text its editor can write and no more (habbo-js <c>wired_setup</c>, the
/// options compared with Habbo's live editor in docs/wired-effects.md): none for an effect whose
/// editor has no text input, each input joined by a tab cut to its own length, so a long bot
/// name cannot push the message after it out, and a text area to its own lines. Ours kept up to
/// the hotel's 2000 characters as one string, which also cut a full Give Reward short.
/// </summary>
public sealed class WiredEffectTextLimitTests
{
    private const int BOX = 1;

    private const string FIGURE =
        "hd-180-1.ch-3030-1408.lg-275-110.sh-905-110.hr-828-61.ha-3786-92.ea-1406-0.fa-1201-0";

    private readonly WiredRoom _room = new(8, 8);

    /// <summary>
    /// Their editors write "" (<c>DefaultElement.readStringParamFromForm</c>); a text sent in its
    /// place, even one that would ask for the trigger's text, is not kept.
    /// </summary>
    [Theory]
    [InlineData(typeof(WiredActionToggleItemState), "wf_act_toggle_state")]
    [InlineData(typeof(WiredActionMoveRotateFurni), "wf_act_move_rotate")]
    [InlineData(typeof(WiredActionGiveScore), "wf_act_give_score")]
    [InlineData(typeof(WiredActionLeaveTeam), "wf_act_leave_team")]
    [InlineData(typeof(WiredActionCallStacks), "wf_act_call_stacks")]
    [InlineData(typeof(WiredActionSetFurniTransparency), "wf_act_set_visibility")]
    public async Task An_effect_without_a_text_input_keeps_no_text(Type logic, string name)
    {
        var box = AddBox(logic, name);

        (await SaveAsync([.. box.GetDefaultIntParams()], "$(trigger_text)")).Should().BeTrue();

        box.GetSnapshot().StringParam.Should().BeEmpty();
        box.UsesTriggerText().Should().BeFalse();
    }

    /// <summary>Their one field is the bot name, <c>TextInputParam("", 32, ...)</c>.</summary>
    [Theory]
    [InlineData(typeof(WiredActionBotTeleport), "wf_act_bot_teleport", new int[0])]
    [InlineData(typeof(WiredActionBotMove), "wf_act_bot_move", new int[0])]
    [InlineData(typeof(WiredActionBotGiveHandItem), "wf_act_bot_give_handitem", new[] { 2 })]
    [InlineData(typeof(WiredActionBotFollowAvatar), "wf_act_bot_follow_avatar", new[] { 1 })]
    public async Task A_bot_box_cuts_the_bot_name_to_32_characters(
        Type logic,
        string name,
        int[] ints
    )
    {
        var box = AddBox(logic, name);
        var botName = new string('b', 32);

        (await SaveAsync(ints, botName + "bbbbbbbb")).Should().BeTrue();

        box.GetSnapshot().StringParam.Should().Be(botName);
    }

    /// <summary>
    /// The name, a tab and the message (<c>TextAreaParam(40, -1, 8, -1, 400)</c>): the name is cut
    /// to 32 and the message keeps its 400 characters, then cut to 400 and to 8 lines.
    /// </summary>
    [Theory]
    [InlineData(typeof(WiredActionBotTalk), "wf_act_bot_talk")]
    [InlineData(typeof(WiredActionBotTalkToAvatar), "wf_act_bot_talk_to_avatar")]
    public async Task A_bot_talk_box_cuts_the_name_and_the_message_each_to_its_own(
        Type logic,
        string name
    )
    {
        var box = AddBox(logic, name);
        var botName = new string('b', 32);
        var message = new string('m', 400);

        (await SaveAsync([0, -1, 0], botName + "bbbbbbbb\t" + message + "mm")).Should().BeTrue();
        box.GetSnapshot().StringParam.Should().Be(botName + "\t" + message);

        var eight = string.Join('\n', Enumerable.Range(1, 8).Select(line => $"line {line}"));

        (await SaveAsync([0, -1, 0], botName + "\t" + eight + "\nline 9")).Should().BeTrue();
        box.GetSnapshot().StringParam.Should().Be(botName + "\t" + eight);
    }

    /// <summary>The name, a tab and the figure "Copy My Looks" copied: the name is cut, the figure kept.</summary>
    [Fact]
    public async Task Bot_change_figure_cuts_the_name_and_keeps_the_figure()
    {
        var box = AddBox(typeof(WiredActionBotChangeFigure), "wf_act_bot_clothes");
        var botName = new string('b', 32);

        (await SaveAsync([], botName + "bbbbbbbb\t" + FIGURE)).Should().BeTrue();

        box.GetSnapshot().StringParam.Should().Be(botName + "\t" + FIGURE);
    }

    /// <summary>Show Message's text area is the bot talk boxes' own: 400 characters on 8 lines.</summary>
    [Fact]
    public async Task Show_message_keeps_8_lines()
    {
        var box = AddBox(typeof(WiredActionShowMessage), "wf_act_show_message");
        var eight = string.Join('\n', Enumerable.Range(1, 8).Select(line => $"line {line}"));

        (await SaveAsync([0, 202, -1], eight + "\nline 9")).Should().BeTrue();

        box.GetSnapshot().StringParam.Should().Be(eight);
    }

    /// <summary>The reward pop-up's text area takes 3 lines (<c>TextAreaParam(45, -1, 3, -1, 200)</c>).</summary>
    [Fact]
    public async Task A_give_from_chest_box_keeps_3_lines_of_popup_text()
    {
        var box = AddBox(typeof(WiredActionGiveCurrencyFromChest), "wf_act_give_currency");

        (await SaveAsync([0, 1, 0, -20, 1, 11], "one\ntwo\r\nthree\nfour")).Should().BeTrue();

        box.GetSnapshot().StringParam.Should().Be("one\ntwo\r\nthree");
    }

    /// <summary>
    /// Twenty prizes (<c>GiveReward.MAX_REWARDS</c>), each "type,code,probability" at its longest
    /// (a 100-character code, 3 digits), joined by semicolons: 2139 characters, all kept.
    /// </summary>
    [Fact]
    public async Task Give_reward_keeps_a_full_editor_save()
    {
        var box = AddBox(typeof(WiredActionGiveReward), "wf_act_give_reward");
        var rewards = string.Join(
            ';',
            Enumerable.Range(0, 20).Select(i => $"0,{new string((char)('a' + i), 100)},100")
        );

        rewards.Length.Should().Be(2139);
        (await SaveAsync([0, 0, 0, 1], rewards)).Should().BeTrue();

        box.GetSnapshot().StringParam.Should().Be(rewards);
    }

    /// <summary>Track id and task id, each <c>TextInputParam("", 100, ...)</c>.</summary>
    [Fact]
    public async Task The_reward_track_boxes_cut_each_id_to_100_characters()
    {
        var progress = AddBox(
            typeof(WiredActionProgressRewardTrack),
            "wf_act_progress_reward_track"
        );
        var track = new string('t', 100);
        var task = new string('k', 100);

        (await SaveAsync([0, 0, 1, 1], track + "tt\t" + task + "kk")).Should().BeTrue();
        progress.GetSnapshot().StringParam.Should().Be(track + "\t" + task);

        var reset = AddBox(
            typeof(WiredActionResetRewardTrack),
            "wf_act_reset_reward_track",
            BOX + 1
        );

        (await SaveAsync([], track + "tt", BOX + 1)).Should().BeTrue();
        reset.GetSnapshot().StringParam.Should().Be(track);
    }

    private FurnitureWiredLogic AddBox(Type logic, string name, int id = BOX) =>
        (FurnitureWiredLogic)
            typeof(WiredRoom)
                .GetMethod(nameof(WiredRoom.AddBox))!
                .MakeGenericMethod(logic)
                .Invoke(_room, [id, id, 0, name])!;

    private Task<bool> SaveAsync(int[] ints, string text, int id = BOX) =>
        _room.SaveAsync<UpdateActionMessage>(
            id,
            intParams: ints,
            definitionSpecifics: [0],
            stringParam: text
        );
}
