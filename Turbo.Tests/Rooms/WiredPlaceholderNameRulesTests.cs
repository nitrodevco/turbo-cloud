using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The placeholder add-ons' names are held to the rule the client holds placeholders to
/// (LinkDataframeCodec.placeholderError, AS3 WIN63-202610131318: 1..40 characters, /^\w+$/,
/// trigger_text reserved) and "show all" needs a delimiter, each refused with Habbo's
/// <c>wiredfurni.error.placeholder.*</c> text. Ours saved any name and put ", " in for an empty
/// delimiter.
/// </summary>
public sealed class WiredPlaceholderNameRulesTests
{
    private const int USERNAME = 2;
    private const int VARIABLE = 3;
    private const int CAPTURER = 4;

    private readonly WiredRoom _room = new(8, 8);
    private readonly WiredAddonUsernamePlaceholder _username;

    public WiredPlaceholderNameRulesTests()
    {
        _username = _room.AddBox<WiredAddonUsernamePlaceholder>(
            USERNAME,
            0,
            0,
            "wf_xtra_text_output_username"
        );
        _room.AddBox<WiredAddonVariablePlaceholder>(VARIABLE, 1, 0, "wf_xtra_text_output_variable");
        _room.AddBox<WiredAddonVariableCapturer>(CAPTURER, 2, 0, "wf_xtra_text_input_variable");
    }

    [Theory]
    [InlineData("", 0, WiredSaveErrors.PLACEHOLDER_NAME_LENGTH)]
    [InlineData(
        "a_placeholder_of_forty_one_characters_xxx",
        0,
        WiredSaveErrors.PLACEHOLDER_NAME_LENGTH
    )]
    [InlineData("first name", 0, WiredSaveErrors.PLACEHOLDER_NAME_SYNTAX)]
    [InlineData("trigger_text", 0, WiredSaveErrors.PLACEHOLDER_RESERVED)]
    [InlineData("names", 1, WiredSaveErrors.PLACEHOLDER_DELIMITER_EMPTY)]
    [InlineData("names\t", 1, WiredSaveErrors.PLACEHOLDER_DELIMITER_EMPTY)]
    public async Task A_username_placeholder_is_refused_with_Habbos_text(
        string stringParam,
        int showAll,
        string key
    ) =>
        (
            await _room.SaveWithResultAsync<UpdateAddonMessage>(
                USERNAME,
                intParams: [showAll],
                stringParam: stringParam
            )
        )
            .ErrorKey.Should()
            .Be(key);

    [Fact]
    public async Task A_valid_placeholder_is_saved_with_or_without_show_all()
    {
        (
            await _room.SaveWithResultAsync<UpdateAddonMessage>(
                USERNAME,
                intParams: [0],
                stringParam: "name"
            )
        )
            .IsSaved.Should()
            .BeTrue();
        (
            await _room.SaveWithResultAsync<UpdateAddonMessage>(
                USERNAME,
                intParams: [1],
                stringParam: "names\t, "
            )
        )
            .IsSaved.Should()
            .BeTrue();
    }

    [Fact]
    public async Task The_variable_placeholder_and_the_capturer_hold_their_names_to_the_same_rule()
    {
        (
            await _room.SaveWithResultAsync<UpdateAddonMessage>(
                VARIABLE,
                intParams: [1, 1, 0],
                stringParam: "score"
            )
        )
            .ErrorKey.Should()
            .Be(WiredSaveErrors.PLACEHOLDER_DELIMITER_EMPTY);
        (
            await _room.SaveWithResultAsync<UpdateAddonMessage>(
                CAPTURER,
                intParams: [0],
                stringParam: "my-word"
            )
        )
            .ErrorKey.Should()
            .Be(WiredSaveErrors.PLACEHOLDER_NAME_SYNTAX);
    }

    /// <summary>
    /// qlab-ctx29 a1 and a2 (official client capture 2026-12-21): a Username placeholder saved
    /// "ABC" opened as "abc", one saved "u", a tab and "x" without "show all" opened as "u", and a
    /// name of 35 was kept; a capturer saved "cap", a tab and "x" was refused with
    /// <c>name_syntax</c>. Ours kept the case and the text after the tab, and saved the capturer.
    /// </summary>
    [Theory]
    [InlineData(0, "ABC", "abc")]
    [InlineData(0, "u\tx", "u")]
    [InlineData(1, "Names\t, ", "names\t, ")]
    [InlineData(0, "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task A_placeholder_is_stored_as_Habbo_stores_it(
        int showAll,
        string sent,
        string stored
    )
    {
        (
            await _room.SaveAsync<UpdateAddonMessage>(
                USERNAME,
                intParams: [showAll],
                stringParam: sent
            )
        )
            .Should()
            .BeTrue();

        _username.GetSnapshot().StringParam.Should().Be(stored);
    }

    [Fact]
    public async Task A_capturer_name_with_a_tab_is_refused() =>
        (
            await _room.SaveWithResultAsync<UpdateAddonMessage>(
                CAPTURER,
                intParams: [0],
                stringParam: "cap\tx"
            )
        )
            .ErrorKey.Should()
            .Be(WiredSaveErrors.PLACEHOLDER_NAME_SYNTAX);
}
