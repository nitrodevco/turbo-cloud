using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// An add-on keeps the text its editor can write and no more (habbo-js
/// <c>wired_setup/addons</c>, the options compared with Habbo's live editor in
/// docs/wired-addons.md): none for an add-on whose editor has no text input, and each input's own
/// length for the others. Ours kept up to the hotel's 2000 characters in every one.
/// </summary>
public sealed class WiredAddonTextLimitTests
{
    private const int BOX = 1;

    private readonly WiredRoom _room = new(8, 8);

    /// <summary>
    /// Their editors write "" (<c>DefaultElement.readStringParamFromForm</c>); a text sent in its
    /// place is not kept.
    /// </summary>
    [Theory]
    [InlineData(typeof(WiredAddonRandomActions), "wf_xtra_random")]
    [InlineData(typeof(WiredAddonExecutionLimit), "wf_xtra_execution_limit")]
    [InlineData(typeof(WiredAddonMovementPhysics), "wf_xtra_mov_physics")]
    [InlineData(typeof(WiredAddonAnimationTime), "wf_xtra_anim_time")]
    [InlineData(typeof(WiredAddonExecuteInOrder), "wf_xtra_exec_in_order")]
    [InlineData(typeof(WiredAddonFurniSelectorFilter), "wf_xtra_filter_furni")]
    [InlineData(typeof(WiredAddonFilterUsersByVariable), "wf_xtra_filter_users_by_var")]
    [InlineData(typeof(WiredAddonLinkSpeaker), "wf_xtra_link_speaker")]
    public async Task An_addon_without_a_text_input_keeps_no_text(Type logic, string name)
    {
        var box = AddBox(logic, name);

        (await SaveAsync([.. box.GetDefaultIntParams()], "$(trigger_text)")).Should().BeTrue();

        box.GetSnapshot().StringParam.Should().BeEmpty();
    }

    /// <summary>
    /// "Show all" writes the name, a tab and the delimiter, whose input is
    /// <c>TextInputParam("", 5, ...)</c> (<c>PlaceholderTypeSection</c>).
    /// </summary>
    [Theory]
    [InlineData(typeof(WiredAddonUsernamePlaceholder), "wf_xtra_text_output_username")]
    [InlineData(typeof(WiredAddonFurniNamePlaceholder), "wf_xtra_text_output_furni_name")]
    public async Task A_placeholders_delimiter_is_cut_to_five_characters(Type logic, string name)
    {
        var box = AddBox(logic, name);

        (await SaveAsync([1], "u\t, and then")).Should().BeTrue();

        box.GetSnapshot().StringParam.Should().Be("u\t, and");
    }

    /// <summary>What the editor writes in full stays as written (official lab replay: "u\t,").</summary>
    [Fact]
    public async Task A_placeholder_keeps_the_name_and_delimiter_its_editor_writes()
    {
        var box = AddBox(typeof(WiredAddonUsernamePlaceholder), "wf_xtra_text_output_username");

        (await SaveAsync([1], "u\t,")).Should().BeTrue();

        box.GetSnapshot().StringParam.Should().Be("u\t,");
    }

    /// <summary>
    /// The name is <c>TextInputParam("", 32, ...)</c> and the value
    /// <c>TextInputParam("", 100)</c>, joined by a tab (<c>GlobalPlaceholderAddon</c>).
    /// </summary>
    [Fact]
    public async Task The_global_placeholder_cuts_its_name_and_its_value_each_to_its_input()
    {
        var box = AddBox(typeof(WiredAddonGlobalPlaceholder), "wf_xtra_global_placeholder");

        (await SaveAsync([0, 0, 0], new string('n', 40) + "\t" + new string('v', 120)))
            .Should()
            .BeTrue();

        box.GetSnapshot()
            .StringParam.Should()
            .Be(new string('n', 32) + "\t" + new string('v', 100));
    }

    /// <summary>The text area is <c>TextAreaParam(100, -1, 30, -1, 1e3)</c>: 30 lines.</summary>
    [Fact]
    public async Task The_text_connector_keeps_thirty_lines()
    {
        var box = AddBox(typeof(WiredAddonVariableTextConnector), "wf_xtra_var_text_connector");
        var lines = Enumerable.Range(1, 40).Select(i => $"{i}=t{i}").ToArray();

        (await SaveAsync([], string.Join('\r', lines))).Should().BeTrue();

        box.GetSnapshot().StringParam.Should().Be(string.Join('\r', lines.Take(30)));
    }

    /// <summary>The manual table's text area takes 1000 characters (<c>TextAreaParam(60, -1, -1, 30, 1e3)</c>).</summary>
    [Fact]
    public async Task The_level_up_table_is_cut_to_a_thousand_characters()
    {
        var box = AddBox(typeof(WiredAddonVariableLevelUp), "wf_xtra_var_lvlup_system");
        var table = string.Join('\n', Enumerable.Range(1, 400).Select(i => $"{i}={i}"));

        (await SaveAsync([0, 0], table)).Should().BeTrue();

        box.GetSnapshot().StringParam.Should().Be(table[..1000]);
    }

    private FurnitureWiredLogic AddBox(Type logic, string name) =>
        (FurnitureWiredLogic)
            typeof(WiredRoom)
                .GetMethod(nameof(WiredRoom.AddBox))!
                .MakeGenericMethod(logic)
                .Invoke(_room, [BOX, BOX, 0, name])!;

    private Task<bool> SaveAsync(int[] ints, string text) =>
        _room.SaveAsync<UpdateAddonMessage>(BOX, intParams: ints, stringParam: text);
}
