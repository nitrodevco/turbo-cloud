using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Turbo.Assets.Conversion;
using Turbo.Assets.Hab;
using Turbo.Habbo.Client.Theme;
using Turbo.Tests.Assets;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// The UI theme built from a window manager library: a hand-made library with one themed element
/// (a border, style 0) drawn by a nine-slice skin, and an icon set. What is
/// checked is what nitro-react reads out of the bundle: the variant and cascade in
/// <c>theme-variants.json</c>, each sprite's pixels at its frame in <c>theme.png</c> with its edge
/// extruded into the gutter round it, and the asset names the bundle lists.
/// </summary>
public sealed class ClientThemeTests
{
    private const string XML = "text/xml";
    private const string PNG = "image/png";

    /// <summary>The nine-slice's sheet: three by three pixels, each its own colour.</summary>
    private static readonly RgbaImage BORDER_SHEET = Image(3, 3, (x, y) =>
        [(byte)(40 + (x * 70)), (byte)(30 + (y * 80)), (byte)(10 + (x * 20) + (y * 5)), 255]
    );

    /// <summary>The icon set's sheet: two icons of two by two pixels side by side.</summary>
    private static readonly RgbaImage ICON_SHEET = Image(4, 2, (x, y) =>
        [(byte)(x * 60), (byte)(y * 120), 200, (byte)(100 + (x * 30))]
    );

    /// <summary>A grid cell's entity name, scale on each axis, and place in the three by three skin.</summary>
    private static readonly (string Name, string H, string V, int X, int Y)[] CELLS =
    [
        ("top_left", "fixed", "fixed", 0, 0),
        ("top", "strech", "fixed", 1, 0),
        ("top_right", "move", "fixed", 2, 0),
        ("left", "fixed", "strech", 0, 1),
        ("center", "strech", "strech", 1, 1),
        ("right", "move", "strech", 2, 1),
        ("bottom_left", "fixed", "move", 0, 2),
        ("bottom", "strech", "move", 1, 2),
        ("bottom_right", "move", "move", 2, 2),
    ];

    private const string BORDER_ASSET = "theme-habbo-border-border-default";

    [Fact]
    public void The_variants_say_what_the_element_row_its_layout_and_its_skin_say()
    {
        var theme = ClientTheme.Build(Library())!;
        var file = JsonNode.Parse(theme.Files[ClientTheme.VARIANTS])!;

        JsonNode
            .DeepEquals(
                file["variants"]!["border"]!["0"],
                JsonNode.Parse(
                    """
                    {
                        "tintColor": "#418db0",
                        "textStyle": "b_title",
                        "textColor": "#112233",
                        "layout": { "minWidth": 40, "minHeight": 30, "paddingLeft": 3, "paddingTop": 4, "paddingRight": 5, "paddingBottom": 6 },
                        "layer": { "kind": "nineSlice", "textureKey": "habbo-border-border-default-src", "leftWidth": 1, "topHeight": 1, "rightWidth": 1, "bottomHeight": 1 }
                    }
                    """
                )
            )
            .Should()
            .BeTrue(file["variants"]!["border"]!["0"]!.ToJsonString());

        // The layout places a border at its own style: what style 0 cascades to that child.
        file["cascade"]!["border"]!["0"]!.ToJsonString().Should().Be("""{"border":"0"}""");
        file["icons"]!
            .ToJsonString()
            .Should()
            .Be(
                """{"1":{"x":0,"y":0,"width":2,"height":2},"2":{"x":2,"y":0,"width":2,"height":2}}"""
            );
        file["version"]!.GetValue<int>().Should().Be(1);
        file["textures"]!.ToJsonString().Should().Be("{}");
    }

    [Fact]
    public void Each_sprite_is_on_the_sheet_with_its_own_edge_round_it_under_the_names_the_bundle_lists()
    {
        var theme = ClientTheme.Build(Library())!;
        var sheet = RgbaImage.Decode(theme.Files[ClientTheme.SHEET]);
        var frames = JsonNode.Parse(theme.Files[ClientTheme.SPRITESHEET])!["frames"]!.AsObject();

        theme.AssetNames.Should().Equal(BORDER_ASSET, "theme-icon-set");
        frames.Select(x => x.Key).Order(StringComparer.Ordinal).Should().Equal(theme.AssetNames);

        foreach (
            var (name, source) in new[]
            {
                (BORDER_ASSET, BORDER_SHEET),
                ("theme-icon-set", ICON_SHEET),
            }
        )
        {
            var frame = frames[name]!["frame"]!;
            var (x, y) = (frame["x"]!.GetValue<int>(), frame["y"]!.GetValue<int>());

            (frame["w"]!.GetValue<int>(), frame["h"]!.GetValue<int>())
                .Should()
                .Be((source.Width, source.Height));
            sheet
                .Crop(x, y, source.Width, source.Height, source.Width, source.Height)
                .SameAs(source)
                .Should()
                .BeTrue($"{name} is drawn as the library has it");

            // One pixel out on every side is the sprite's own nearest edge pixel, corners included.
            var gutter = sheet.Crop(
                x - 1,
                y - 1,
                source.Width + 2,
                source.Height + 2,
                source.Width + 2,
                source.Height + 2
            );
            var extruded = Image(source.Width + 2, source.Height + 2, (gx, gy) =>
                Pixel(
                    source,
                    Math.Clamp(gx - 1, 0, source.Width - 1),
                    Math.Clamp(gy - 1, 0, source.Height - 1)
                )
            );

            gutter.SameAs(extruded).Should().BeTrue($"{name}'s edge is extruded into its gutter");
        }
    }

    [Fact]
    public void A_theme_changed_before_it_is_packed_is_drawn_as_changed()
    {
        var theme = ClientTheme.Read(Library())!;
        var own = Image(5, 4, (x, y) => [(byte)(x * 9), (byte)(y * 11), 7, 255]);
        var sprites = new Dictionary<string, RgbaImage>(theme.Sprites)
        {
            [BORDER_ASSET] = own,
            ["theme-added"] = own,
        };

        theme.Variants["variants"]!["border"]!["0"]!["tintColor"] = "#ff0000";

        var packed = ClientTheme.Pack(theme with { Sprites = sprites });
        var frame = JsonNode.Parse(packed.Files[ClientTheme.SPRITESHEET])!["frames"]![
            BORDER_ASSET
        ]!["frame"]!;

        packed.AssetNames.Should().Equal("theme-added", BORDER_ASSET, "theme-icon-set");
        RgbaImage
            .Decode(packed.Files[ClientTheme.SHEET])
            .Crop(frame["x"]!.GetValue<int>(), frame["y"]!.GetValue<int>(), 5, 4, 5, 4)
            .SameAs(own)
            .Should()
            .BeTrue();
        JsonNode.Parse(packed.Files[ClientTheme.VARIANTS])!["variants"]!["border"]!["0"]![
            "tintColor"
        ]!
            .GetValue<string>()
            .Should()
            .Be("#ff0000");
    }

    [Fact]
    public void A_theme_goes_into_the_bundle_in_place_of_the_one_there_and_out_of_it_again()
    {
        const string ASSETS = "habbo-window-manager-com.json";
        var theme = ClientTheme.Build(Library())!;
        var files = new Dictionary<string, byte[]>
        {
            [ASSETS] =
                """{"type":"habbo-window-manager-com","assets":[{"name":"habbo-window-manager-com-close"},{"name":"theme-old"}]}"""u8.ToArray(),
            ["templates.json"] = "{}"u8.ToArray(),
        };

        ClientTheme.Put(files, theme);

        files
            .Keys.Should()
            .BeEquivalentTo(
                ASSETS,
                "templates.json",
                ClientTheme.SHEET,
                ClientTheme.SPRITESHEET,
                ClientTheme.VARIANTS
            );
        Encoding
            .UTF8.GetString(files[ASSETS])
            .Should()
            .Be(
                $$"""{"type":"habbo-window-manager-com","assets":[{"name":"habbo-window-manager-com-close"},{"name":"{{BORDER_ASSET}}"},{"name":"theme-icon-set"}]}"""
            );

        ClientTheme.Put(files, null);

        files.Keys.Should().BeEquivalentTo(ASSETS, "templates.json");
        Encoding
            .UTF8.GetString(files[ASSETS])
            .Should()
            .Be(
                """{"type":"habbo-window-manager-com","assets":[{"name":"habbo-window-manager-com-close"}]}"""
            );
    }

    /// <summary>
    /// Build 140's cutscene border (style 17) is a variant as the library describes it. Only the styles
    /// hand-written rules once listed were built, so the release's new skins (borders 17 and 109,
    /// which the groups windows draw everywhere) were left out of the theme and drawn as border 0.
    /// </summary>
    [Fact]
    public void A_new_row_is_a_variant_as_the_library_describes_it()
    {
        var theme = ClientTheme.Build(
            HabLibrary.Read(
                Hab(
                    """<window type="border" style="17" renderer="skin" asset="habbo_skin_border_xml" layout="border" />"""
                )
            )
        )!;
        var variant = JsonNode.Parse(theme.Files[ClientTheme.VARIANTS])!["variants"]!["border"]![
            "17"
        ];

        variant.Should().NotBeNull();
        variant!["layer"]!["kind"]!.GetValue<string>().Should().Be("nineSlice");
        theme.LeftOut.Should().BeEmpty();
    }

    /// <summary>
    /// Build 140's dialog frame (style 8) draws its title bar with a container of its own (style 10),
    /// and nitro-theme draws no container: a variant for the frame would be drawn without its bar. It
    /// is left out, and the build says so.
    /// </summary>
    [Fact]
    public void A_row_whose_layout_places_a_skinned_container_is_left_out_and_said()
    {
        var theme = ClientTheme.Build(
            HabLibrary.Read(
                Hab(
                    """
                    <window type="border" style="17" renderer="skin" asset="habbo_skin_border_xml" layout="border" />
                    <window type="frame" style="8" renderer="skin" asset="habbo_skin_border_xml" window_layout="habbo_window_layout_frame_dialog_xml" layout="border" />
                    <window type="container" style="10" renderer="skin" asset="habbo_skin_border_xml" layout="border" />
                    """,
                    (
                        "habbo_window_layout_frame_dialog_xml",
                        """
                        <layout width="160" height="96">
                            <window>
                                <container name="titlebar" style="10" x="0" y="0" width="160" height="47" />
                                <label name="header_title_text" x="72" y="22" width="54" height="20" />
                            </window>
                        </layout>
                        """
                    )
                )
            )
        )!;
        var variants = JsonNode.Parse(theme.Files[ClientTheme.VARIANTS])!["variants"]!;

        variants["frame"]!.AsObject().ContainsKey("8").Should().BeFalse();
        variants["header"]!.AsObject().ContainsKey("frame-8").Should().BeFalse();
        theme
            .LeftOut.Should()
            .Equal(
                "frame 8: its window layout places titlebar (container 10), whose skin the theme does not draw"
            );
    }

    /// <summary>
    /// A scrollable list draws nothing itself and places a scrollbar, a window drawn with a skin of
    /// its own that nitro-theme draws from the scrollbar's parts: the list is a variant all the same,
    /// sized as its window layout says.
    /// </summary>
    [Fact]
    public void A_row_whose_layout_places_a_skinned_control_is_a_variant()
    {
        var theme = ClientTheme.Build(
            HabLibrary.Read(
                Hab(
                    """
                    <window type="border" style="0" renderer="skin" asset="habbo_skin_border_xml" layout="border" />
                    <window type="scrollable_itemlist_vertical" style="0" renderer="null" window_layout="habbo_window_layout_scrollable_itemlist_vertical_xml" />
                    <window type="scrollbar_vertical" style="0" renderer="skin" asset="habbo_skin_border_xml" layout="border" />
                    """,
                    (
                        "habbo_window_layout_scrollable_itemlist_vertical_xml",
                        """
                        <layout width="40" height="40">
                            <window>
                                <itemlist_vertical name="_ITEMLIST" x="0" y="0" width="23" height="40" style="0" />
                                <scrollbar_vertical name="_SCROLLBAR" x="23" y="0" width="17" height="40" style="0" />
                            </window>
                        </layout>
                        """
                    )
                )
            )
        )!;
        var variant = JsonNode.Parse(theme.Files[ClientTheme.VARIANTS])!["variants"]![
            "scrollableItemListVertical"
        ]!["0"];

        variant!["layout"]!["minWidth"]!.GetValue<int>().Should().Be(40);
        variant["layout"]!["minHeight"]!.GetValue<int>().Should().Be(40);
        theme.LeftOut.Should().BeEmpty();
    }

    /// <summary>
    /// A checkbox is drawn at its skin's own size (3 by 3 here), whatever its window layout's size:
    /// that takes its caption in. The caption's margins stay its padding. The size was the rules'
    /// for every control drawn so (checkboxes, radio buttons, scrollbar arrows), and a new one's had
    /// none.
    /// </summary>
    [Fact]
    public void A_control_drawn_at_its_skins_size_is_as_big_as_its_skin()
    {
        var theme = ClientTheme.Build(
            HabLibrary.Read(
                Hab(
                    """<window type="checkbox" style="7" renderer="skin" asset="habbo_skin_border_xml" window_layout="habbo_window_layout_checkbox_xml" layout="border" />""",
                    (
                        "habbo_window_layout_checkbox_xml",
                        """
                        <layout width="50" height="21">
                            <window>
                                <text name="_CAPTION_TEXT" x="0" y="0" width="50" height="21" tags="title">
                                    <variables>
                                        <var key="margins">
                                            <value>
                                                <Map>
                                                    <var key="left" value="23" type="int" />
                                                    <var key="top" value="4" type="int" />
                                                </Map>
                                            </value>
                                        </var>
                                    </variables>
                                </text>
                            </window>
                        </layout>
                        """
                    )
                )
            )
        )!;
        var layout = JsonNode.Parse(theme.Files[ClientTheme.VARIANTS])!["variants"]!["checkBox"]![
            "7"
        ]!["layout"]!.AsObject();

        layout["width"]!.GetValue<int>().Should().Be(3);
        layout["height"]!.GetValue<int>().Should().Be(3);
        layout["paddingLeft"]!.GetValue<int>().Should().Be(23);
        layout.ContainsKey("minWidth").Should().BeFalse();
        layout.ContainsKey("minHeight").Should().BeFalse();
    }

    /// <summary>
    /// A scrollbar's track is as wide across as its skin (3 here) and has no length of its own: the
    /// rules had illumina's 9 pixel tracks 10 and 8 across, and its horizontal ones nothing.
    /// </summary>
    [Fact]
    public void A_scrollbar_track_is_as_wide_across_as_its_skin()
    {
        var theme = ClientTheme.Build(
            HabLibrary.Read(
                Hab(
                    """
                    <window type="scrollbar_slider_track_vertical" style="7" renderer="skin" asset="habbo_skin_border_xml" layout="border" />
                    <window type="scrollbar_slider_track_horizontal" style="7" renderer="skin" asset="habbo_skin_border_xml" layout="border" />
                    """
                )
            )
        )!;
        var variants = JsonNode.Parse(theme.Files[ClientTheme.VARIANTS])!["variants"]!;
        var vertical = variants["scrollbarSliderTrackVertical"]!["7"]!["layout"]!.AsObject();
        var horizontal = variants["scrollbarSliderTrackHorizontal"]!["7"]!["layout"]!.AsObject();

        vertical["minWidth"]!.GetValue<int>().Should().Be(3);
        vertical.ContainsKey("minHeight").Should().BeFalse();
        horizontal["minHeight"]!.GetValue<int>().Should().Be(3);
        horizontal.ContainsKey("minWidth").Should().BeFalse();
    }

    /// <summary>
    /// A header's fields are its window layout's: the caption's top and chip, the <c>_CONTROLS</c>
    /// list's top, the menu and help buttons. Its close button names no style, so it is drawn in the
    /// header's (<c>WindowParser</c>: a window with no style takes its parent's), as the black
    /// header's black close button is. The frame that places it gives its margins and height.
    /// </summary>
    [Fact]
    public void A_header_is_its_layouts_and_its_frame_places_it()
    {
        var theme = ClientTheme.Build(
            HabLibrary.Read(
                Hab(
                    """
                    <window type="header" style="1" renderer="skin" asset="habbo_skin_border_xml" window_layout="habbo_window_layout_header_xml" layout="border" />
                    <window type="frame" style="1" renderer="skin" asset="habbo_skin_border_xml" window_layout="habbo_window_layout_frame_xml" layout="border" />
                    """,
                    (
                        "habbo_window_layout_header_xml",
                        """
                        <layout width="100" height="15">
                            <window>
                                <container name="header_container" x="0" y="0" width="100" height="15">
                                    <children>
                                        <label name="header_title_text" x="4" y="0" width="12" height="15" background="true" tags="_TITLE">
                                            <params><param name="relative_horizontal_scale_center" /></params>
                                            <variables>
                                                <var key="text_style" value="frame_title" />
                                                <var key="margins">
                                                    <value><Map><var key="left" value="8" type="int" /><var key="top" value="1" type="int" /></Map></value>
                                                </var>
                                            </variables>
                                        </label>
                                        <closebutton name="header_button_menu" style="5" x="1" y="0" width="15" height="15" tags="menu" />
                                        <itemlist_horizontal x="60" y="2" width="40" height="15" tags="_CONTROLS">
                                            <children>
                                                <closebutton name="header_button_help" style="4" x="0" y="0" width="15" height="15" tags="help" />
                                                <closebutton name="header_button_close" x="20" y="0" width="15" height="15" tags="close" />
                                            </children>
                                        </itemlist_horizontal>
                                    </children>
                                </container>
                            </window>
                        </layout>
                        """
                    ),
                    (
                        "habbo_window_layout_frame_xml",
                        """
                        <layout width="40" height="40">
                            <window>
                                <header name="titlebar" x="6" y="6" width="28" height="15" />
                                <container name="content_area" x="6" y="25" width="28" height="8" />
                            </window>
                        </layout>
                        """
                    )
                )
            )
        )!;
        var json = JsonNode.Parse(theme.Files[ClientTheme.VARIANTS])!;
        var header = json["variants"]!["header"]!["1"]!.AsObject();
        var layout = header["layout"]!.AsObject();

        header["captionTop"]!.GetValue<int>().Should().Be(1);
        header["needsBgChip"]!.GetValue<bool>().Should().BeTrue();
        header["controlsTop"]!.GetValue<int>().Should().Be(2);
        header["menuButton"]!["variant"]!.GetValue<string>().Should().Be("5");
        header["menuButton"]!["left"]!.GetValue<int>().Should().Be(1);
        header["helpButton"]!.GetValue<string>().Should().Be("4");
        json["cascade"]!["header"]!["1"]!["closeButton"]!.GetValue<string>().Should().Be("1");
        layout["marginLeft"]!.GetValue<int>().Should().Be(6);
        layout["marginTop"]!.GetValue<int>().Should().Be(6);
        layout["marginRight"]!.GetValue<int>().Should().Be(6);
        layout["height"]!.GetValue<int>().Should().Be(15);
        layout
            .Select(x => x.Key)
            .Should()
            .NotContain(["minWidth", "minHeight", "marginBottom", "paddingLeft", "paddingTop"]);
    }

    /// <summary>
    /// A frame's content area is where its layout places <c>content_area</c>, its top below the title
    /// bar; frames with the same margins share one variant. Its scaler sits where the layout pins
    /// <c>_FRAME_SCALER</c>: a corner of its own size, or a strip along an edge it stretches with.
    /// It cascades only what nitro-theme's <c>Frame</c> draws from it, its scaler in the frame's
    /// style: the rest of its layout (an illumina frame's close button, a border in style 0) is the
    /// frame's own, and the windows of its content have their template's styles.
    /// </summary>
    [Fact]
    public void A_frame_places_its_content_and_its_scaler()
    {
        static string Frame(string scaler) => $"""
            <layout width="40" height="40">
                <window>
                    <header name="titlebar" x="6" y="6" width="28" height="15" />
                    <container name="content_area" x="6" y="25" width="28" height="8" />
                    {scaler}
                </window>
            </layout>
            """;

        var theme = ClientTheme.Build(
            HabLibrary.Read(
                Hab(
                    """
                    <window type="frame" style="0" renderer="skin" asset="habbo_skin_border_xml" window_layout="habbo_window_layout_frame_xml" layout="border" />
                    <window type="frame" style="1" renderer="skin" asset="habbo_skin_border_xml" window_layout="habbo_window_layout_frame_strip_xml" layout="border" />
                    <window type="scaler" style="0" renderer="skin" asset="habbo_skin_border_xml" layout="border" />
                    <window type="scaler" style="1" renderer="null" />
                    <window type="closebutton" style="0" renderer="skin" asset="habbo_skin_border_xml" layout="border" />
                    <window type="border" style="0" renderer="skin" asset="habbo_skin_border_xml" layout="border" />
                    """,
                    (
                        "habbo_window_layout_frame_xml",
                        Frame(
                            """<scaler name="_FRAME_SCALER" x="25" y="25" width="15" height="15" />"""
                        )
                    ),
                    (
                        "habbo_window_layout_frame_strip_xml",
                        Frame(
                            """
                            <scaler name="_FRAME_SCALER" x="0" y="30" width="40" height="10">
                                <params><param name="relative_horizontal_scale_strech" /></params>
                            </scaler>
                            <closebutton name="close" x="30" y="6" width="8" height="8" tags="close" />
                            <border style="0" x="0" y="0" width="40" height="40" />
                            """
                        )
                    )
                )
            )
        )!;
        var json = JsonNode.Parse(theme.Files[ClientTheme.VARIANTS])!;
        var variants = json["variants"]!;
        var area = variants["contentArea"]!["0"]!["layout"]!;
        var corner = variants["scaler"]!["0"]!["layout"]!.AsObject();
        var strip = variants["scaler"]!["1"]!["layout"]!.AsObject();

        area["marginLeft"]!.GetValue<int>().Should().Be(6);
        area["marginTop"]!.GetValue<int>().Should().Be(4);
        area["marginRight"]!.GetValue<int>().Should().Be(6);
        area["marginBottom"]!.GetValue<int>().Should().Be(7);
        json["cascade"]!["frame"]!["1"]!["contentArea"]!.GetValue<string>().Should().Be("0");
        variants["contentArea"]!.AsObject().ContainsKey("1").Should().BeFalse();
        corner["right"]!.GetValue<int>().Should().Be(0);
        corner["bottom"]!.GetValue<int>().Should().Be(0);
        corner["width"]!.GetValue<int>().Should().Be(15);
        strip["left"]!.GetValue<int>().Should().Be(0);
        strip["right"]!.GetValue<int>().Should().Be(0);
        strip["height"]!.GetValue<int>().Should().Be(10);
        strip.ContainsKey("width").Should().BeFalse();
        json["cascade"]!["frame"]!["1"]!
            .AsObject()
            .Select(x => x.Key)
            .Should()
            .BeEquivalentTo("header", "scaler", "contentArea");
        json["cascade"]!["frame"]!["1"]!["scaler"]!.GetValue<string>().Should().Be("1");
    }

    /// <summary>
    /// A caption its layout centres both ways (a tooltip's: <c>relative_horizontal_scale_center</c> and
    /// <c>relative_vertical_scale_center</c>) stays in the middle of the window whatever its size; one
    /// centred one way only says nothing of the other.
    /// </summary>
    [Fact]
    public void A_caption_centred_both_ways_is_in_the_middle_of_its_window()
    {
        static string Tooltip(string parameters) => $"""
            <layout width="20" height="22">
                <window>
                    <label name="_BTN_TEXT" x="0" y="6" width="20" height="22" tags="title">
                        <params>{parameters}</params>
                    </label>
                </window>
            </layout>
            """;

        var theme = ClientTheme.Build(
            HabLibrary.Read(
                Hab(
                    """
                    <window type="tooltip" style="0" renderer="skin" asset="habbo_skin_border_xml" window_layout="habbo_window_layout_tooltip_xml" layout="border" />
                    <window type="tooltip" style="1" renderer="skin" asset="habbo_skin_border_xml" window_layout="habbo_window_layout_tooltip_1_xml" layout="border" />
                    """,
                    (
                        "habbo_window_layout_tooltip_xml",
                        Tooltip(
                            """<param name="relative_horizontal_scale_center" /><param name="relative_vertical_scale_center" />"""
                        )
                    ),
                    (
                        "habbo_window_layout_tooltip_1_xml",
                        Tooltip("""<param name="relative_horizontal_scale_center" />""")
                    )
                )
            )
        )!;
        var variants = JsonNode.Parse(theme.Files[ClientTheme.VARIANTS])!["variants"]!["tooltip"]!;
        var centred = variants["0"]!["layout"]!;
        var across = variants["1"]!["layout"]!.AsObject();

        centred["justifyContent"]!.GetValue<string>().Should().Be("center");
        centred["alignItems"]!.GetValue<string>().Should().Be("center");
        across.ContainsKey("justifyContent").Should().BeFalse();
        across.ContainsKey("alignItems").Should().BeFalse();
    }

    /// <summary>
    /// A drop menu's open list sits where its window layout places <c>_DROPLIST_ITEMLIST</c>: so far
    /// from the frame's left, top and right.
    /// </summary>
    [Fact]
    public void A_drop_menus_list_is_inset_as_its_layout_places_it()
    {
        var theme = ClientTheme.Build(
            HabLibrary.Read(
                Hab(
                    """
                    <window type="dropmenu" style="0" renderer="skin" asset="habbo_skin_border_xml" window_layout="habbo_window_layout_dropmenu_xml" layout="border" />
                    """,
                    (
                        "habbo_window_layout_dropmenu_xml",
                        """
                        <layout width="40" height="22">
                            <window>
                                <label name="_DROPLIST_TITLETEXT" x="10" y="4" width="10" height="14" tags="title" />
                                <scrollable_itemlist_vertical name="_DROPLIST_ITEMLIST" x="6" y="2" width="26" height="18" />
                            </window>
                        </layout>
                        """
                    )
                )
            )
        )!;
        var inset = JsonNode.Parse(theme.Files[ClientTheme.VARIANTS])!["variants"]!["dropmenu"]![
            "0"
        ]!["listInset"]!;

        inset["left"]!.GetValue<int>().Should().Be(6);
        inset["top"]!.GetValue<int>().Should().Be(2);
        inset["right"]!.GetValue<int>().Should().Be(8);
    }

    [Fact]
    public void A_library_with_no_element_description_cannot_be_read()
    {
        var hab = HabLibrary.Read(
            NitroConverterTests.Hab(("habbo_skin_border_xml", XML, Encoding.UTF8.GetBytes(Skin())))
        );

        var build = () => ClientTheme.Build(hab);

        build.Should().Throw<FormatException>().WithMessage("*habbo_element_description_xml*");
    }

    [Fact]
    public void A_library_whose_elements_draw_nothing_has_no_theme()
    {
        var hab = HabLibrary.Read(
            NitroConverterTests.Hab(
                (
                    "habbo_element_description_xml",
                    XML,
                    Encoding.UTF8.GetBytes(
                        """<elements><window type="border" style="0" /></elements>"""
                    )
                )
            )
        );

        ClientTheme.Build(hab).Should().BeNull();
    }

    /// <summary>
    /// Illumina's multi middle button (container button 106): a face that takes the tint, and one
    /// untinted 1px etch line along its bottom. A stateful component is sized by its art, which
    /// once made that lone untinted piece a sprite, and a sprite fills the button: the etch's pixel
    /// covered the face. It is a nine-slice with the line in its bottom row, as nitro-theme's
    /// <c>skinGroupLayers</c> places it.
    /// </summary>
    [Fact]
    public void A_lone_untinted_strip_of_a_button_face_is_placed_along_its_edge_not_stretched_over_it()
    {
        var sheet = Image(1, 4, (_, y) => [(byte)(60 * y), 120, 200, 255]);
        var hab = NitroConverterTests.Hab(
            (
                "habbo_element_description_xml",
                XML,
                Encoding.UTF8.GetBytes(
                    """
                    <elements>
                        <window type="container_button" style="106" renderer="skin" asset="illumina_light_skin_button_multi_middle_xml" layout="multi_middle" />
                    </elements>
                    """
                )
            ),
            (
                "illumina_light_skin_button_multi_middle_xml",
                XML,
                Encoding.UTF8.GetBytes(
                    """
                    <skin>
                        <templates>
                            <template name="face" asset="illumina_light_button_multi">
                                <entities>
                                    <entity name="button_top_center"><region><Rectangle x="0" y="0" width="1" height="1" /></region></entity>
                                    <entity name="button_center_center"><region><Rectangle x="0" y="1" width="1" height="1" /></region></entity>
                                    <entity name="button_bottom_center"><region><Rectangle x="0" y="2" width="1" height="1" /></region></entity>
                                    <entity name="button_etch_center"><region><Rectangle x="0" y="3" width="1" height="1" /></region></entity>
                                </entities>
                            </template>
                        </templates>
                        <layouts>
                            <layout name="multi_middle">
                                <entities>
                                    <entity name="button_top_center" colorize="true"><region><Rectangle x="0" y="0" width="11" height="4" /></region><scale horizontal="strech" vertical="fixed" /></entity>
                                    <entity name="button_center_center" colorize="true"><region><Rectangle x="0" y="4" width="11" height="10" /></region><scale horizontal="strech" vertical="strech" /></entity>
                                    <entity name="button_bottom_center" colorize="true"><region><Rectangle x="0" y="14" width="11" height="4" /></region><scale horizontal="strech" vertical="move" /></entity>
                                    <entity name="button_etch_center" colorize="false"><region><Rectangle x="0" y="18" width="11" height="1" /></region><scale horizontal="strech" vertical="move" /></entity>
                                </entities>
                            </layout>
                        </layouts>
                        <states><state name="default" template="face" layout="multi_middle" /></states>
                    </skin>
                    """
                )
            ),
            ("illumina_light_button_multi_png", PNG, sheet.EncodePng())
        );

        var theme = ClientTheme.Build(HabLibrary.Read(hab))!;
        var variant = JsonNode.Parse(theme.Files[ClientTheme.VARIANTS])!["variants"]![
            "containerButton"
        ]!["106"]!;

        variant["overlays"]!["default"]!["kind"]!.GetValue<string>().Should().Be("nineSlice");
        variant["overlays"]!["default"]!
            .ToJsonString()
            .Should()
            .Contain(
                """
                "leftWidth":0,"topHeight":4,"rightWidth":0,"bottomHeight":5
                """
            );
        variant["states"]!["default"]!["kind"]!.GetValue<string>().Should().Be("nineSlice");
    }

    /// <summary>The window manager library: the element row, its window layout, its skin and sheet, and the icon set.</summary>
    private static HabLibrary Library() => HabLibrary.Read(WindowManagerHab());

    /// <summary>The window manager library's .hab, as a release carries it.</summary>
    internal static byte[] WindowManagerHab() =>
        NitroConverterTests.Hab(
            (
                "habbo_element_description_xml",
                XML,
                Encoding.UTF8.GetBytes(
                    """
                    <elements>
                        <window type="border" style="0" renderer="skin" asset="habbo_skin_border_xml" window_layout="habbo_window_layout_border_xml" layout="border" color="0xff418db0" />
                    </elements>
                    """
                )
            ),
            (
                "habbo_window_layout_border_xml",
                XML,
                Encoding.UTF8.GetBytes(
                    """
                    <layout width="40" height="30">
                        <window>
                            <border style="0" x="0" y="0" width="40" height="30">
                                <children>
                                    <label name="caption" tags="title, _EXCLUDE">
                                        <variables>
                                            <var key="text_style" value="b_title" />
                                            <var key="text_color" value="0xff112233" />
                                            <var key="margins">
                                                <value>
                                                    <Map>
                                                        <var key="left" value="3" />
                                                        <var key="top" value="4" />
                                                        <var key="right" value="5" />
                                                        <var key="bottom" value="6" />
                                                    </Map>
                                                </value>
                                            </var>
                                        </variables>
                                    </label>
                                </children>
                            </border>
                        </window>
                    </layout>
                    """
                )
            ),
            ("habbo_skin_border_xml", XML, Encoding.UTF8.GetBytes(Skin())),
            // The skin names its sheet without `_png`, as the client's do.
            ("habbo_border_png", PNG, BORDER_SHEET.EncodePng()),
            (
                "habbo_skin_icon_set_xml",
                XML,
                Encoding.UTF8.GetBytes(
                    """
                    <skin>
                        <variables><variable key="sheet" value="habbo_icons" /></variables>
                        <templates>
                            <template name="icon_1" asset="$sheet"><entities><entity name="icon"><region><Rectangle x="0" y="0" width="2" height="2" /></region></entity></entities></template>
                            <template name="icon_2" asset="$sheet"><entities><entity name="icon"><region><Rectangle x="2" y="0" width="2" height="2" /></region></entity></entities></template>
                        </templates>
                    </skin>
                    """
                )
            ),
            ("habbo_icons_png", PNG, ICON_SHEET.EncodePng())
        );

    /// <summary>A window manager library of the given element rows, each drawn with the border's skin, and the other files given.</summary>
    private static byte[] Hab(string rows, params (string Name, string Xml)[] files) =>
        NitroConverterTests.Hab([
            (
                "habbo_element_description_xml",
                XML,
                Encoding.UTF8.GetBytes($"<elements>{rows}</elements>")
            ),
            ("habbo_skin_border_xml", XML, Encoding.UTF8.GetBytes(Skin())),
            ("habbo_border_png", PNG, BORDER_SHEET.EncodePng()),
            .. files.Select(x => (x.Name, XML, Encoding.UTF8.GetBytes(x.Xml))),
        ]);

    /// <summary>A three by three nine-slice skin: each pixel of the sheet one cell, fixed, stretched or moving as its place says.</summary>
    private static string Skin()
    {
        static string Rect(int x, int y) =>
            $"""<region><Rectangle x="{x}" y="{y}" width="1" height="1" /></region>""";

        var regions = string.Concat(
            CELLS.Select(x => $"""<entity name="{x.Name}">{Rect(x.X, x.Y)}</entity>""")
        );
        var placed = string.Concat(
            CELLS.Select(x =>
                $"""<entity name="{x.Name}">{Rect(x.X, x.Y)}<scale horizontal="{x.H}" vertical="{x.V}" /></entity>"""
            )
        );

        return $"""
            <skin>
                <templates><template name="border" asset="habbo_border"><entities>{regions}</entities></template></templates>
                <layouts><layout name="border"><entities>{placed}</entities></layout></layouts>
                <states><state name="default" template="border" layout="border" /></states>
            </skin>
            """;
    }

    private static RgbaImage Image(int width, int height, Func<int, int, byte[]> pixel)
    {
        var pixels = new byte[width * height * 4];

        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
            pixel(x, y).CopyTo(pixels, ((y * width) + x) * 4);

        return new RgbaImage(width, height, pixels);
    }

    private static byte[] Pixel(RgbaImage image, int x, int y) =>
        image.Pixels.AsSpan(((y * image.Width) + x) * 4, 4).ToArray();
}
