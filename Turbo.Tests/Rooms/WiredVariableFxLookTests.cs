using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons.VariableFx;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A variable fx is sent with a colour and width its style offers: one it does not offer becomes
/// the style's default, as the client's editor resolves it (<c>VariableFxEditorMetadata.optionIn</c>,
/// VariableFxEditorState.as:140-142, WIN63-202610201032).
/// </summary>
public sealed class WiredVariableFxLookTests
{
    private const int BOX = 2;
    private const int VARIABLE = 10;

    private readonly WiredRoom _room = new(8, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    // A fresh Health Points box: the editor's colour, width and renderer -1 are sent as
    // 1000 / 2 / 10 (official client capture 2026-10-24T12-52-38 and 16-07-38, wired matrix
    // addon.1200.R2/R5).
    [InlineData(0, -1, -1, -1, 1000, 2, 10)]
    // The single heart offers a colour and no width: bronze and -1 stay (official client capture
    // 2026-10-17T00-31-23, config 2147418763).
    [InlineData(3, 100, -1, 11, 100, -1, 11)]
    public async Task A_health_points_fx_is_sent_with_a_look_its_style_offers(
        int style,
        int color,
        int width,
        int renderer,
        int sentColor,
        int sentWidth,
        int sentRenderer
    )
    {
        var fx = _room.AddBox<WiredAddonVariableFxHealthPoints>(BOX, 0, 0, "wf_xtra_varfx_hp");

        var intParams = BoxWithLook(style, color, width, renderer);

        (await _room.SaveAsync<UpdateAddonMessage>(BOX, intParams: intParams)).Should().BeTrue();
        await fx.LoadWiredAsync(Ct);

        var config = fx.BuildConfig();

        (config.ColorId, config.WidthId, config.RendererId)
            .Should()
            .Be((sentColor, sentWidth, sentRenderer));
    }

    // The Christmas styles client build 116 added to the style table (VariableFxPreviewStyles):
    // one that is not in ours is sent as the category's first style.
    [Theory]
    [InlineData(typeof(WiredAddonVariableFxBossBar), 2, 100, "xmas26.snowman", "#3C5B92", "true")]
    [InlineData(typeof(WiredAddonVariableFxStatusBar), 22, 2, "xmas26.tree", "#368349", "false")]
    [InlineData(
        typeof(WiredAddonVariableFxStatusBar),
        23,
        2,
        "xmas26.snowball",
        "#acdafa",
        "false"
    )]
    public async Task A_christmas_style_is_sent_as_itself(
        Type box,
        int style,
        int renderer,
        string icon,
        string color,
        string metallic
    )
    {
        FurnitureWiredVariableFxLogic fx =
            box == typeof(WiredAddonVariableFxBossBar)
                ? _room.AddBox<WiredAddonVariableFxBossBar>(BOX, 0, 0, "wf_xtra_varfx_boss")
                : _room.AddBox<WiredAddonVariableFxStatusBar>(BOX, 0, 0, "wf_xtra_varfx_status");

        (
            await _room.SaveAsync<UpdateAddonMessage>(
                BOX,
                intParams: BoxWithLook(style, -1, -1, renderer)
            )
        )
            .Should()
            .BeTrue();
        await fx.LoadWiredAsync(Ct);

        var config = fx.BuildConfig();

        (config.StyleId, config.ColorId, config.RendererId).Should().Be((style, -1, renderer));
        config.Extra.Should().Contain("icon", icon);
        config.Extra.Should().Contain("color", color);
        config.Extra.Should().Contain("metallic", metallic);
    }

    // Each campaign of the client's icon picker, and an icon it does not have.
    [Theory]
    [InlineData("ranch.corn", true)]
    [InlineData("xmas26.ticket_green", true)]
    [InlineData("xmas26.nothing", false)]
    public async Task A_number_display_is_sent_with_an_icon_the_client_has(string icon, bool sent)
    {
        var fx = _room.AddBox<WiredAddonVariableFxNumberDisplay>(BOX, 0, 0, "wf_xtra_varfx_number");

        (
            await _room.SaveAsync<UpdateAddonMessage>(
                BOX,
                intParams: BoxWithLook(0, 1, -1, 201),
                stringParam: icon
            )
        )
            .Should()
            .BeTrue();
        await fx.LoadWiredAsync(Ct);

        fx.BuildConfig().Extra.GetValueOrDefault("icon").Should().Be(sent ? icon : null);
    }

    /// <summary>
    /// Habbo refuses no look and stores one the category has (official client capture 2026-12-25,
    /// qlab-ctx63 to ctx65). Ours refused style 99, and stored a renderer of another style.
    /// </summary>
    [Theory]
    [InlineData(typeof(WiredAddonVariableFxProgressBar), 99, 5, 3, 2, 0, 5, 3, 0)]
    [InlineData(typeof(WiredAddonVariableFxProgressBar), 1, 5, 3, 3, 1, 5, 3, 2)]
    [InlineData(typeof(WiredAddonVariableFxNumberDisplay), 0, -1, -1, -1, 0, 1, -1, 201)]
    [InlineData(typeof(WiredAddonVariableFxLevellingProgress), 0, -1, -1, -1, 0, 1001, 2, 20)]
    public async Task A_look_is_stored_as_the_category_has_it(
        Type box,
        int style,
        int color,
        int width,
        int renderer,
        int storedStyle,
        int storedColor,
        int storedWidth,
        int storedRenderer
    )
    {
        var ints = await StoreAsync(box, BoxWithLook(style, color, width, renderer));

        ints.Skip(6).Take(4).Should().Equal(storedStyle, storedColor, storedWidth, storedRenderer);
    }

    /// <summary>
    /// A Levelling Progress shows its level's range and stores none; a Number Display shows none
    /// and keeps what it was sent (qlab-ctx64 and ctx65).
    /// </summary>
    [Theory]
    [InlineData(typeof(WiredAddonVariableFxLevellingProgress), -1, -1, -1, -1)]
    [InlineData(typeof(WiredAddonVariableFxNumberDisplay), 0, 9, 0, 4)]
    public async Task A_category_without_a_range_of_its_own_stores_what_Habbo_does(
        Type box,
        params int[] stored
    )
    {
        var sent = BoxWithLook(0, -1, -1, -1);
        (sent[10], sent[11], sent[12], sent[13]) = (0, 9, 0, 4);

        (await StoreAsync(box, sent)).Skip(10).Take(4).Should().Equal(stored);
    }

    /// <summary>
    /// An override without a variable is off, the holder it is read on is the fx's own kind or the
    /// room, and the audience's value goes when none is asked for (qlab-ctx63 and ctx64).
    /// </summary>
    [Fact]
    public async Task What_an_fx_box_does_not_use_is_not_stored()
    {
        var sent = BoxWithLook(0, 1000, 2, 10);
        // Overrides on without a variable, read on furni (0) and on the room (-10); "everyone"
        // with a value.
        (sent[14], sent[15], sent[16], sent[17]) = (1, 1, 0, -10);
        (sent[18], sent[19]) = (0, 77);

        var ints = await StoreAsync(typeof(WiredAddonVariableFxHealthPoints), sent);

        ints.Skip(14).Take(6).Should().Equal(0, 0, 1, -10, 0, 0);
    }

    // With its variable picked the override stays on, on a category without a range too
    // (qlab-ctx64 f1 and ctx65 f1, f2).
    [Theory]
    [InlineData(typeof(WiredAddonVariableFxProgressBar))]
    [InlineData(typeof(WiredAddonVariableFxLevellingProgress))]
    [InlineData(typeof(WiredAddonVariableFxNumberDisplay))]
    public async Task An_override_with_its_variable_stays_on(Type box)
    {
        var variable = _room.AddBox<WiredVariableUser>(VARIABLE, 3, 3, "wf_var_user");
        (
            await _room.SaveAsync<UpdateVariableMessage>(
                VARIABLE,
                intParams: [(int)WiredAvailabilityType.Persistent, 1],
                stringParam: "hp"
            )
        )
            .Should()
            .BeTrue();
        await variable.LoadWiredAsync(Ct);

        var sent = BoxWithLook(0, -1, -1, -1);
        (sent[14], sent[15]) = (1, 1);

        var ints = await StoreAsync(
            box,
            sent,
            [variable.GetVarSnapshot().VariableId.ToString(), "0", "0"]
        );

        ints.Skip(14).Take(2).Should().Equal(1, 0);
    }

    [Fact]
    public async Task The_audiences_value_is_stored_where_one_is_asked_for()
    {
        var sent = BoxWithLook(0, 1000, 2, 10);
        sent[1] = (int)VariableFxVisibilityType.HasVariableWithValue;
        (sent[18], sent[19]) = (0, 77);

        (await StoreAsync(typeof(WiredAddonVariableFxHealthPoints), sent))
            .Skip(18)
            .Take(2)
            .Should()
            .Equal(0, 77);
    }

    private async Task<IEnumerable<int>> StoreAsync(
        Type box,
        int[] intParams,
        string[]? variableIds = null
    )
    {
        var fx = (FurnitureWiredVariableFxLogic)
            typeof(WiredRoom)
                .GetMethod(nameof(WiredRoom.AddBox))!
                .MakeGenericMethod(box)
                .Invoke(_room, [BOX, 0, 0, "wf_xtra_varfx"])!;

        (
            await _room.SaveAsync<UpdateAddonMessage>(
                BOX,
                intParams: intParams,
                variableIds: variableIds
            )
        )
            .Should()
            .BeTrue();

        return fx.GetSnapshot().IntParams;
    }

    /// <summary>The official server's fresh box (wired matrix addon.1200.R1) with the look under test.</summary>
    private static int[] BoxWithLook(int style, int color, int width, int renderer) =>
        [
            1,
            2,
            0,
            7,
            0,
            3000,
            style,
            color,
            width,
            renderer,
            0,
            0,
            0,
            100,
            0,
            0,
            1,
            1,
            0,
            0,
            0,
            0,
            0,
        ];
}
