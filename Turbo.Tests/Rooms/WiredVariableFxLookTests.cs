using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons.VariableFx;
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
