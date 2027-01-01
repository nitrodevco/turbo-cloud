using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A condition keeps the text its editor can write and no more (habbo-js
/// <c>wired_setup/conditions</c>, the options compared with Habbo's live editor in
/// docs/wired-conditions.md): none for a condition whose editor has no text input, and the
/// input's own length for the others. Ours kept up to the hotel's 2000 characters in every one.
/// </summary>
public sealed class WiredConditionTextLimitTests
{
    private const int BOX = 1;

    private readonly WiredRoom _room = new(8, 8);

    /// <summary>
    /// Their editors write "" (<c>DefaultElement.readStringParamFromForm</c>); a text sent in its
    /// place is not kept.
    /// </summary>
    [Theory]
    [InlineData(typeof(WiredConditionItemHasHabbo), "wf_cnd_furnis_hv_avtrs")]
    [InlineData(typeof(WiredNegativeConditionItemHasItems), "wf_cnd_not_furni_on")]
    [InlineData(typeof(WiredConditionRoomHabboCount), "wf_cnd_user_count_in")]
    [InlineData(typeof(WiredConditionHabboInTeam), "wf_cnd_actor_in_team")]
    [InlineData(typeof(WiredConditionHabboHasHanditem), "wf_cnd_has_handitem")]
    [InlineData(typeof(WiredConditionTimerMoreThan), "wf_cnd_time_more_than")]
    [InlineData(typeof(WiredConditionEntityDirection), "wf_cnd_actor_dir")]
    [InlineData(typeof(WiredConditionValidMoves), "wf_cnd_valid_moves")]
    public async Task A_condition_without_a_text_input_keeps_no_text(Type logic, string name)
    {
        var box = AddBox(logic, name);

        (await SaveAsync([.. box.GetDefaultIntParams()], "$(trigger_text)")).Should().BeTrue();

        box.GetSnapshot().StringParam.Should().BeEmpty();
    }

    /// <summary>
    /// "Badge code:" is <c>TextInputParam("", 1e3, ...)</c>, and an action's filter "17" or
    /// "dance 4". A timezone is one name of the tz database, and one the server does not know is
    /// stored as none (WiredGamesTimeEditorTests).
    /// </summary>
    [Theory]
    [InlineData(typeof(WiredConditionHabboHasWearingBadge), "wf_cnd_wearing_badge", 1000)]
    [InlineData(typeof(WiredNegativeConditionHabboHasWearingBadge), "wf_cnd_not_wearing_b", 1000)]
    [InlineData(typeof(WiredConditionHabboPerformsAction), "wf_cnd_user_performs_action", 7)]
    public async Task A_condition_with_a_text_input_cuts_the_text_to_the_inputs_length(
        Type logic,
        string name,
        int length
    )
    {
        var box = AddBox(logic, name);
        var text = new string('1', length);

        (await SaveAsync([.. box.GetDefaultIntParams()], text + "1111")).Should().BeTrue();

        box.GetSnapshot().StringParam.Should().Be(text);
    }

    /// <summary>
    /// "Specific user" is <c>TextInputParam("", 32, ...)</c>, and Habbo kept a name of 500
    /// characters whole (official client capture 2026-12-25, qlab-ctx63). Ours cut it at 32.
    /// </summary>
    [Theory]
    [InlineData(typeof(WiredConditionExecutorMatches), "wf_cnd_triggerer_match")]
    [InlineData(typeof(WiredNegativeConditionExecutorMatches), "wf_cnd_not_triggerer_match")]
    public async Task A_user_name_past_its_inputs_length_is_kept(Type logic, string name)
    {
        var box = AddBox(logic, name);
        var text = new string('a', 500);

        (await SaveAsync([.. box.GetDefaultIntParams()], text)).Should().BeTrue();

        box.GetSnapshot().StringParam.Should().Be(text);
    }

    /// <summary>What the editors write in full stays as written.</summary>
    [Theory]
    [InlineData(
        typeof(WiredConditionTimeMatches),
        "wf_cnd_match_time",
        "America/Argentina/ComodRivadavia"
    )]
    [InlineData(
        typeof(WiredConditionHabboPerformsAction),
        "wf_cnd_user_performs_action",
        "dance 4"
    )]
    [InlineData(typeof(WiredConditionGroupMember), "wf_cnd_actor_in_group", "2147483647")]
    public async Task A_condition_keeps_the_longest_text_its_editor_writes(
        Type logic,
        string name,
        string text
    )
    {
        var box = AddBox(logic, name);

        (await SaveAsync([.. box.GetDefaultIntParams()], text)).Should().BeTrue();

        box.GetSnapshot().StringParam.Should().Be(text);
    }

    private FurnitureWiredLogic AddBox(Type logic, string name) =>
        (FurnitureWiredLogic)
            typeof(WiredRoom)
                .GetMethod(nameof(WiredRoom.AddBox))!
                .MakeGenericMethod(logic)
                .Invoke(_room, [BOX, BOX, 0, name])!;

    private Task<bool> SaveAsync(int[] ints, string text) =>
        _room.SaveAsync<UpdateConditionMessage>(
            BOX,
            intParams: ints,
            definitionSpecifics: [0],
            stringParam: text
        );
}
