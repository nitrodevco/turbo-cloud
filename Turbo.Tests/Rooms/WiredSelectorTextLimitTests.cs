using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Selectors;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A selector and a coded variable keep the text their editors can write and no more (habbo-js
/// <c>wired_setup/selectors</c> and <c>wired_setup/variables</c>, compared with Habbo's live
/// editors in docs/wired-selectors.md and docs/wired-variables.md). A selector kept up to the
/// hotel's 2000 characters whatever its editor; a quest or daily task variable gave the room its
/// name did not use to its code.
/// </summary>
public sealed class WiredSelectorTextLimitTests
{
    private const int BOX = 1;

    private readonly WiredRoom _room = new(8, 8);

    /// <summary>
    /// Their editors write "" (<c>DefaultElement.readStringParamFromForm</c>); a text sent in its
    /// place is not kept.
    /// </summary>
    [Theory]
    [InlineData(typeof(WiredSelectorItemsByType), "wf_slc_furni_bytype")]
    [InlineData(typeof(WiredSelectorSelectedItems), "wf_slc_furni_picks")]
    [InlineData(typeof(WiredSelectorEntitiesByType), "wf_slc_users_bytype")]
    [InlineData(typeof(WiredSelectorEntitiesInTeam), "wf_slc_users_team")]
    [InlineData(typeof(WiredSelectorEntitiesInArea), "wf_slc_users_area")]
    [InlineData(typeof(WiredSelectorEntitiesWithHanditem), "wf_slc_users_handitem")]
    [InlineData(typeof(WiredSelectorItemsWithAltitude), "wf_slc_furni_altitude")]
    [InlineData(typeof(WiredSelectorRemoteSelection), "wf_slc_remote")]
    public async Task A_selector_without_a_text_keeps_none(Type logic, string name)
    {
        var box = AddBox(logic, name);

        (await SaveSelectorAsync([.. box.GetDefaultIntParams()], "$(trigger_text)"))
            .Should()
            .BeTrue();

        box.GetSnapshot().StringParam.Should().BeEmpty();
    }

    /// <summary>
    /// A group's id from the list, and the sign or dance the action is narrowed to: "dance 4" is
    /// the longest the editor writes.
    /// </summary>
    [Theory]
    [InlineData(typeof(WiredSelectorEntitiesInGroup), "wf_slc_users_group", 10)]
    [InlineData(typeof(WiredSelectorEntitiesByAction), "wf_slc_users_byaction", 7)]
    public async Task A_selector_with_a_text_cuts_it_to_the_longest_its_editor_writes(
        Type logic,
        string name,
        int length
    )
    {
        var box = AddBox(logic, name);
        var text = new string('1', length);

        (await SaveSelectorAsync([.. box.GetDefaultIntParams()], text + "1111")).Should().BeTrue();

        box.GetSnapshot().StringParam.Should().Be(text);
    }

    /// <summary>
    /// The names' text area takes 1000 characters, written joined by tabs. A blank line counts
    /// towards the 20 names (WiredSaveErrorKeysTests), so the text runs past 1000 here in spaces.
    /// </summary>
    [Fact]
    public async Task Users_by_name_keeps_a_thousand_characters_of_names()
    {
        var box = AddBox(typeof(WiredSelectorEntitiesByName), "wf_slc_users_byname");
        var names = string.Join('\t', Enumerable.Repeat(new string('a', 30), 20));

        (await SaveSelectorAsync([], names + new string(' ', 1200))).Should().BeTrue();

        box.GetSnapshot().StringParam.Should().HaveLength(1000).And.StartWith(names);
    }

    /// <summary>What the editor writes stays as written (official lab replay).</summary>
    [Fact]
    public async Task Users_by_name_keeps_the_names_its_editor_writes()
    {
        var box = AddBox(typeof(WiredSelectorEntitiesByName), "wf_slc_users_byname");

        (await SaveSelectorAsync([], "a2\ta1\tFrank")).Should().BeTrue();

        box.GetSnapshot().StringParam.Should().Be("a2\ta1\tFrank");
    }

    /// <summary>
    /// The code's input is <c>TextInputParam("", 500)</c> for a quest and a quest chain and
    /// <c>TextInputParam("", 100, ...)</c> for a daily task, after the name and a tab.
    /// </summary>
    [Theory]
    [InlineData(typeof(WiredVariableQuest), "wf_var_quest", 500)]
    [InlineData(typeof(WiredVariableQuestChain), "wf_var_quest_chain", 500)]
    [InlineData(typeof(WiredVariableDailyTask), "wf_var_dailytask", 100)]
    public async Task A_coded_variable_cuts_its_code_to_the_inputs_length(
        Type logic,
        string name,
        int length
    )
    {
        var box = AddBox(logic, name);
        var code = new string('1', length);

        (
            await _room.SaveAsync<UpdateVariableMessage>(
                BOX,
                intParams: [],
                stringParam: "q\t" + code + "1111"
            )
        )
            .Should()
            .BeTrue();

        box.GetSnapshot().StringParam.Should().Be("q\t" + code);
    }

    private FurnitureWiredLogic AddBox(Type logic, string name) =>
        (FurnitureWiredLogic)
            typeof(WiredRoom)
                .GetMethod(nameof(WiredRoom.AddBox))!
                .MakeGenericMethod(logic)
                .Invoke(_room, [BOX, BOX, 0, name])!;

    private Task<bool> SaveSelectorAsync(int[] ints, string text) =>
        _room.SaveAsync<UpdateSelectorMessage>(
            BOX,
            intParams: ints,
            definitionSpecifics: [false, false],
            stringParam: text
        );
}
