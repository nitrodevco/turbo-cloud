using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Turbo.Assets.Conversion;

namespace Turbo.Gamedata.Habbo.Client.Theme;

/// <summary>
/// The theme's variants (<c>theme-variants.json</c>), built from the client's window manager
/// library, with the port's corrections over them (<see cref="ThemeRules"/>). A variant is a theme
/// component's style (<c>frame</c> style 3, <c>button</c> style 0), and every row of the library's
/// element description whose window type a component draws is one. What the client says of it is
/// read off its row and the window layout the row names, the way <c>WindowManager</c> builds the
/// window: its colour is the variant's <c>tintColor</c>, the layout's size its
/// <c>layout.minWidth</c> / <c>minHeight</c>, the layout's caption its <c>textStyle</c>,
/// <c>textColor</c> and padding, the layout's drop shadow its <c>dropShadow</c>, and the themed
/// windows the layout places what it cascades to its children. The rules only correct a variant,
/// or add one the library has no row for (a frame's content area).
/// </summary>
internal static partial class ThemeVariants
{
    /// <summary>The icon set's sheet in the bundle: <c>habbo_icons_png</c>, texture key <c>icon-set-src</c>.</summary>
    public const string ICON_SET_ASSET = "theme-icon-set";

    /// <summary>The Flash window type each theme component (by its cascade key) draws.</summary>
    private static readonly Dictionary<string, string> COMPONENT_ELEMENTS = new()
    {
        ["border"] = "border",
        ["bubble"] = "bubble",
        ["bubblePointerDown"] = "bubble_pointer_down",
        ["bubblePointerLeft"] = "bubble_pointer_left",
        ["bubblePointerRight"] = "bubble_pointer_right",
        ["bubblePointerUp"] = "bubble_pointer_up",
        ["button"] = "button",
        ["buttonGroupCenter"] = "button_group_center",
        ["buttonGroupLeft"] = "button_group_left",
        ["buttonGroupRight"] = "button_group_right",
        ["buttonThick"] = "button_thick",
        ["checkBox"] = "checkbox",
        ["closeButton"] = "closebutton",
        ["containerButton"] = "container_button",
        ["droplist"] = "droplist",
        ["droplistItem"] = "droplist_item",
        ["dropmenu"] = "dropmenu",
        ["dropmenuItem"] = "dropmenu_item",
        ["frame"] = "frame",
        ["framePointerDown"] = "frame_pointer_down",
        ["header"] = "header",
        ["iconButton"] = "iconbutton",
        ["radioButton"] = "radiobutton",
        ["region"] = "region",
        ["scaler"] = "scaler",
        ["scrollableItemGridVertical"] = "scrollable_itemgrid_vertical",
        ["scrollableItemListVertical"] = "scrollable_itemlist_vertical",
        ["scrollbarSliderBarHorizontal"] = "scrollbar_slider_bar_horizontal",
        ["scrollbarSliderBarVertical"] = "scrollbar_slider_bar_vertical",
        ["scrollbarSliderButtonDown"] = "scrollbar_slider_button_down",
        ["scrollbarSliderButtonLeft"] = "scrollbar_slider_button_left",
        ["scrollbarSliderButtonRight"] = "scrollbar_slider_button_right",
        ["scrollbarSliderButtonUp"] = "scrollbar_slider_button_up",
        ["scrollbarSliderTrackHorizontal"] = "scrollbar_slider_track_horizontal",
        ["scrollbarSliderTrackVertical"] = "scrollbar_slider_track_vertical",
        ["tabButton"] = "tab_button",
        ["tabContent"] = "tab_content",
        ["tabContext"] = "tab_context",
        ["tooltip"] = "tooltip",
    };

    private static readonly Dictionary<string, string> ELEMENT_COMPONENTS = COMPONENT_ELEMENTS
        .GroupBy(x => x.Value)
        .ToDictionary(x => x.Key, x => x.Last().Key);

    /// <summary>
    /// The components drawn at their skin's own size: every entity of their skin is <c>fixed</c>, so
    /// <c>BitmapSkinRenderer</c> copies it as it is whatever the window's size, and nitro-theme sizes
    /// the box to it. A window layout's size is not theirs: a checkbox's takes its caption in.
    /// </summary>
    private static readonly HashSet<string> SKIN_SIZED_COMPONENTS =
    [
        "checkBox",
        "framePointerDown",
        "iconButton",
        "radioButton",
        "scaler",
        "scrollbarSliderButtonDown",
        "scrollbarSliderButtonLeft",
        "scrollbarSliderButtonRight",
        "scrollbarSliderButtonUp",
    ];

    /// <summary>
    /// The components drawn at their skin's own size across, as long as they are laid out along: a
    /// scrollbar's track, whose skin is <c>fixed</c> across and stretches along. The value is the
    /// minimum it takes across; nitro-theme's scrollbar sizes it no other way.
    /// </summary>
    private static readonly Dictionary<string, bool> SKIN_ACROSS_COMPONENTS = new()
    {
        ["scrollbarSliderTrackHorizontal"] = false,
        ["scrollbarSliderTrackVertical"] = true,
    };

    /// <summary>
    /// The parts of a frame's layout nitro-theme's <c>Frame</c> draws through its cascade: its title
    /// bar, its scaler and its pointer. The rest of the layout (an illumina frame's close button, the
    /// modal frame's body) is the frame's own, drawn by its title bar or not at all: a frame cascades
    /// none of it, or the windows of its content would take the frame layout's styles. They take
    /// their template's, which gives each one its parent's when it names none.
    /// </summary>
    private static readonly HashSet<string> FRAME_PARTS = ["header", "scaler", "framePointerDown"];

    /// <summary>The component a frame's content is: no window type of its own, the frame layout's <c>content_area</c>.</summary>
    private const string CONTENT_AREA = "contentArea";

    /// <summary>The header variant a frame's own title bar is: <c>frame-&lt;style&gt;</c>.</summary>
    private const string TITLEBAR_PREFIX = "frame-";

    /// <summary>
    /// <c>theme-variants.json</c> (less its icon set) and the sprites it names: a variant for every
    /// row of a window type a component draws, and every variant the rules name, each built over
    /// what the client's files say of it with the rule's corrections over that, and the title bar
    /// of every frame that draws its own. <c>LeftOut</c> says which rows have no variant, and why:
    /// one whose window layout places a container with a skin of its own (frame 8's title bar) would
    /// be drawn without it.
    /// </summary>
    public static (
        JsonObject File,
        Dictionary<string, RgbaImage> Sprites,
        List<string> LeftOut
    ) Build(ThemeLibrary library, JsonObject rules)
    {
        var rows = library.ElementRows();
        var variants = new JsonObject();
        var cascades = new JsonObject();
        var sprites = new Dictionary<string, RgbaImage>();
        var leftOut = new List<string>();
        var components = rules["components"] as JsonObject ?? [];
        var frameRows = RowsByStyle(rows, COMPONENT_ELEMENTS["frame"]).Values.ToList();
        var placements = new Dictionary<string, Dictionary<string, JsonObject>>
        {
            ["header"] = HeaderPlacements(library, frameRows),
            ["scaler"] = ScalerPlacements(library, frameRows),
        };
        var contentAreas = ContentAreas(library, frameRows);

        foreach (
            var key in JsKeys(components)
                .Concat(COMPONENT_ELEMENTS.Keys)
                .Append(CONTENT_AREA)
                .Distinct()
        )
        {
            var component = components[key] as JsonObject ?? [];
            var element = component.TryGetPropertyValue("element", out var named)
                ? (string?)named
                : COMPONENT_ELEMENTS.GetValueOrDefault(key);
            var described = RowsByStyle(rows, element);
            var componentVariants = component["variants"] as JsonObject ?? [];
            var componentCascade = component["cascade"] as JsonObject;
            var target = ThemeJson.Ensure(variants, key);
            var derived = key == CONTENT_AREA ? contentAreas.Variants : [];
            var variantStyles = JsOrder(
                described
                    .Keys.Concat(derived.Keys)
                    .Concat(componentVariants.Select(x => x.Key))
                    .Distinct()
            );

            foreach (var style in variantStyles)
            {
                // A frame's title bar: built with the frames, below.
                if (
                    key == "header"
                    && style.StartsWith(TITLEBAR_PREFIX, System.StringComparison.Ordinal)
                )
                    continue;

                var row = described.GetValueOrDefault(style);
                var rule = componentVariants[style] as JsonObject;

                // A row the rules leave as it is, but whose layout draws a part the variant cannot.
                if (
                    !componentVariants.ContainsKey(style)
                    && row is not null
                    && SkinnedContainer(library, rows, row) is { } part
                )
                {
                    leftOut.Add(
                        $"{key} {style}: its window layout places {part}, whose skin the theme does not draw"
                    );

                    continue;
                }

                target[style] = ApplyRule(
                    row is null
                        ? derived.GetValueOrDefault(style)?.DeepClone().AsObject() ?? []
                        : DeriveAll(library, key, row, sprites, placements),
                    rule
                );
            }

            // The cascade: derived for every described style, the rule's over it; kept where it names anything.
            var styles = described
                .Keys.Concat(componentCascade is null ? [] : JsKeys(componentCascade))
                .Distinct();

            foreach (var style in styles)
            {
                var row = described.GetValueOrDefault(style);
                var rule = componentCascade?[style] as JsonObject;
                var cascade = row is null ? [] : DeriveCascade(library, row);

                if (key == "frame")
                {
                    foreach (var part in cascade.Select(x => x.Key).Except(FRAME_PARTS).ToList())
                        _ = cascade.Remove(part);
                }

                if (key == "frame" && contentAreas.ByFrame.TryGetValue(style, out var area))
                    cascade[CONTENT_AREA] = area;

                ThemeJson.Assign(cascade, rule?["set"] as JsonObject);
                Unset(cascade, rule);

                if (cascade.Count > 0)
                    ThemeJson.Ensure(cascades, key)[style] = cascade;
            }
        }

        var frameRule = components["frame"] as JsonObject;
        var headerRule = components["header"] as JsonObject;
        var frames = variants["frame"] as JsonObject ?? [];

        // The frames that draw their own title bar cascade to it, and it to its close button.
        foreach (var (style, row) in RowsByStyle(rows, COMPONENT_ELEMENTS["frame"]))
        {
            var titlebar = frames.ContainsKey(style) ? DeriveTitlebar(library, row) : null;

            if (titlebar is null)
                continue;

            var key = TITLEBAR_PREFIX + style;
            var rule = (headerRule?["cascade"] as JsonObject)?[key] as JsonObject;
            var cascade = titlebar.Value.Cascade;

            ThemeJson.Assign(cascade, rule?["set"] as JsonObject);
            Unset(cascade, rule);

            ThemeJson.Ensure(variants, "header")[key] = ApplyRule(
                titlebar.Value.Variant,
                (headerRule?["variants"] as JsonObject)?[key] as JsonObject
            );

            if (cascade.Count > 0)
                ThemeJson.Ensure(cascades, "header")[key] = cascade;

            var frameCascadeSet =
                ((frameRule?["cascade"] as JsonObject)?[style] as JsonObject)?["set"] as JsonObject;

            if (frameCascadeSet?["header"] is null || !Truthy(frameCascadeSet["header"]))
                ThemeJson.Ensure(ThemeJson.Ensure(cascades, "frame"), style)["header"] = key;
        }

        return (
            new JsonObject
            {
                ["version"] = 1,
                ["variants"] = variants,
                ["cascade"] = cascades,
            },
            sprites,
            leftOut
        );
    }

    /// <summary>
    /// The first container a row's layout places whose style is drawn with a skin of its own - frame
    /// 8's <c>titlebar</c> (style 10), border 18's face and rim (17, 18) - named with its style; null
    /// when there is none. nitro-theme lays a container out and draws none of it, so the variant would
    /// be drawn without that part.
    /// </summary>
    private static string? SkinnedContainer(
        ThemeLibrary library,
        List<ThemeElementRow> rows,
        ThemeElementRow row
    )
    {
        var layout = row.WindowLayout is null ? null : library.WindowLayout(row.WindowLayout);
        var containers = RowsByStyle(rows, "container");

        foreach (var window in layout is null ? [] : ThemeLibrary.LayoutWindows(layout))
        {
            if (window.Node.Tag != "container")
                continue;

            var style = window.Node.Attr("style") ?? "0";
            var skin = containers.GetValueOrDefault(style)?.Skin;

            if (skin is not null && library.Skin(skin) is not null)
                return $"{window.Node.Attr("name") ?? "a container"} (container {style})";
        }

        return null;
    }

    /// <summary>
    /// <c>habbo_skin_icon_set_xml</c>: each <c>&lt;template name="icon_N"&gt;</c> is one rect of
    /// its sheet (<c>habbo_icons_png</c>), and a layout's <c>&lt;icon style="N"&gt;</c> picks it.
    /// The sheet as it is, and the rects by style; null when the library has none.
    /// </summary>
    public static (RgbaImage Image, JsonObject Icons)? IconSet(ThemeLibrary library)
    {
        var root = ThemeXml.Parse(library.Text("habbo_skin_icon_set_xml") ?? "");
        var variables = new Dictionary<string, string?>();

        foreach (var variable in root?.Child("variables")?.ChildrenOf("variable") ?? [])
            variables["$" + ThemeLibrary.Key(variable.Attr("key"))] = variable.Attr("value");

        var icons = new JsonObject();
        string? sheet = null;

        foreach (var template in root?.Child("templates")?.ChildrenOf("template") ?? [])
        {
            var style = IconName().Match(template.Attr("name") ?? "");
            var rect = template
                .Child("entities")
                ?.Child("entity")
                ?.Child("region")
                ?.Child("Rectangle");

            if (!style.Success || rect is null)
                continue;

            sheet ??= variables.GetValueOrDefault(template.Attr("asset") ?? "")
                ?? template.Attr("asset");
            icons[style.Groups[1].Value] = RectOf(rect);
        }

        var data = string.IsNullOrEmpty(sheet) ? null : library.Png(sheet);

        return data is not null && icons.Count > 0
            ? (ThemeLibrary.Decode(data, sheet!), icons)
            : null;
    }

    /// <summary>Everything the client's files say of one variant: its row and window layout's fields, then its skin's art.</summary>
    private static JsonObject DeriveAll(
        ThemeLibrary library,
        string key,
        ThemeElementRow row,
        Dictionary<string, RgbaImage> sprites,
        Dictionary<string, Dictionary<string, JsonObject>> placements
    )
    {
        var art = SkinArt.DeriveArt(
            library,
            key,
            row,
            ComponentAdapter.BY_COMPONENT.GetValueOrDefault(key)
        );

        foreach (var (asset, image) in art?.Sprites ?? [])
            sprites[asset] = image;

        var variant = DeriveVariant(library, row);

        // A container button's children are its template's, placed where the template puts them:
        // its window layout's caption (`habbo_window_layout_button_shiny` for style 7) is not
        // where they go, so neither its text nor its margins and size are the button's.
        if (key == "containerButton")
        {
            _ = variant.Remove("layout");
            _ = variant.Remove("textStyle");
            _ = variant.Remove("textColor");
        }

        ThemeJson.Assign(variant, art?.Fields);

        if (art is not null && SKIN_SIZED_COMPONENTS.Contains(key))
        {
            var box = variant["layout"] as JsonObject ?? [];

            _ = box.Remove("minWidth");
            _ = box.Remove("minHeight");
            box["width"] = ThemeNumbers.Json(art.Width);
            box["height"] = ThemeNumbers.Json(art.Height);
            variant["layout"] = box;
        }

        if (art is not null && SKIN_ACROSS_COMPONENTS.TryGetValue(key, out var vertical))
        {
            var box = variant["layout"] as JsonObject ?? [];

            box[vertical ? "minWidth" : "minHeight"] = ThemeNumbers.Json(
                vertical ? art.Width : art.Height
            );
            variant["layout"] = box;
        }

        if (key == "header")
            DeriveHeader(library, row, variant);

        // Where its frame places it: a placed header is as tall as the frame makes it.
        if (placements.GetValueOrDefault(key)?.GetValueOrDefault(row.Style) is { } placed)
        {
            var box = variant["layout"] as JsonObject ?? [];

            if (key == "header")
                _ = box.Remove("minHeight");

            ThemeJson.Assign(box, placed.DeepClone().AsObject());
            variant["layout"] = box;
        }

        return variant;
    }

    /// <summary>What the client's files say of one variant: the fields its row and window layout give it.</summary>
    private static JsonObject DeriveVariant(ThemeLibrary library, ThemeElementRow row)
    {
        var variant = new JsonObject();
        var tint = ThemeXml.HexColor(row.Color);

        if (tint is not null)
            variant["tintColor"] = tint;

        var layout = row.WindowLayout is null ? null : library.WindowLayout(row.WindowLayout);

        if (layout is null)
            return variant;

        var box = new JsonObject
        {
            ["minWidth"] = ThemeNumbers.Json(layout.Width),
            ["minHeight"] = ThemeNumbers.Json(layout.Height),
        };
        var caption = CaptionOf(layout);

        if (caption is not null)
        {
            var vars = ThemeLibrary.WindowVars(caption);

            if (vars.GetValueOrDefault("text_style") is string { Length: > 0 } textStyle)
                variant["textStyle"] = textStyle;

            if (
                vars.GetValueOrDefault("text_color") is string { Length: > 0 } textColor
                && ThemeXml.HexColor(textColor) is { } color
            )
                variant["textColor"] = color;

            if (vars.GetValueOrDefault("margins") is Dictionary<string, string?> margins)
            {
                box["paddingLeft"] = Margin(margins, "left");
                box["paddingTop"] = Margin(margins, "top");
                box["paddingRight"] = Margin(margins, "right");
                box["paddingBottom"] = Margin(margins, "bottom");
            }

            // Its caption centred both ways (a tooltip's): it stays in the middle of the window
            // whatever the window's size, as the relative scale params keep it.
            var captionParams = ParamsOf(caption);

            if (
                captionParams.Contains("relative_horizontal_scale_center")
                && captionParams.Contains("relative_vertical_scale_center")
            )
            {
                box["justifyContent"] = "center";
                box["alignItems"] = "center";
            }
        }

        variant["layout"] = box;

        if (ThemeLibrary.LayoutDropShadow(layout) is { } shadow)
            variant["dropShadow"] = shadow;

        return variant;
    }

    /// <summary><c>Number(margins.side ?? 0)</c>.</summary>
    private static JsonNode? Margin(Dictionary<string, string?> margins, string side) =>
        ThemeNumbers.Json(
            margins.GetValueOrDefault(side) is { } value ? ThemeNumbers.Parse(value) : 0
        );

    /// <summary>The window a layout draws its caption with: the one tagged <c>title</c>, else its only text.</summary>
    private static ThemeXmlNode? CaptionOf(ThemeWindowLayout layout)
    {
        var windows = ThemeLibrary
            .LayoutWindows(layout)
            .Where(x => x.Node.Tag is "label" or "text")
            .ToList();

        return (
            windows.FirstOrDefault(x => x.Tags.Contains("title"))
            ?? (windows.Count == 1 ? windows[0] : null)
        )?.Node;
    }

    /// <summary>
    /// What a variant cascades to its children: each themed window its layout places, in the style it
    /// is drawn in. The close button is the one tagged <c>close</c>: a header's menu and help buttons
    /// are close buttons too.
    /// </summary>
    private static JsonObject DeriveCascade(ThemeLibrary library, ThemeElementRow row)
    {
        var layout = row.WindowLayout is null ? null : library.WindowLayout(row.WindowLayout);
        var cascade = new JsonObject();

        if (layout is null)
            return cascade;

        var styles = Styles(layout, row.Style);

        foreach (
            var window in ThemeLibrary
                .LayoutWindows(layout)
                .OrderBy(x => x.Tags.Contains("close") ? 0 : 1)
        )
        {
            if (
                ELEMENT_COMPONENTS.TryGetValue(window.Node.Tag, out var key)
                && !cascade.ContainsKey(key)
            )
                cascade[key] = styles[window.Node];
        }

        return cascade;
    }

    /// <summary>
    /// The style each window of a layout is drawn in: its own, else its parent's. <c>WindowParser</c>
    /// gives a window with no <c>style</c> its parent's, and a window builds its layout with itself as
    /// the parent, so the layout's top windows take the row's.
    /// </summary>
    private static Dictionary<ThemeXmlNode, string> Styles(
        ThemeWindowLayout layout,
        string rowStyle
    )
    {
        var styles = new Dictionary<ThemeXmlNode, string>(ReferenceEqualityComparer.Instance);

        void Visit(ThemeXmlNode node, string parent)
        {
            foreach (var entry in node.Children)
            {
                if (entry.Tag is "variables" or "params" or "filters" or "scale")
                    continue;

                if (entry.Tag == "children")
                {
                    Visit(entry, parent);

                    continue;
                }

                var style = entry.Attr("style") ?? parent;

                styles[entry] = style;
                Visit(entry, style);
            }
        }

        Visit(layout.Root, rowStyle);

        return styles;
    }

    /// <summary>
    /// A header row's own fields, off its window layout (<c>habbo_window_layout_header</c>): where its
    /// caption and <c>_CONTROLS</c> list sit, its menu and help buttons, and whether the caption has a
    /// chip of its own (<c>background="true"</c>). It is as tall as its <c>header_container</c>, and
    /// no wider than its frame makes it: the layout's width is the frame's to stretch. The caption's
    /// margins are nitro-theme's <c>Header</c>'s, not the box's padding.
    /// </summary>
    private static void DeriveHeader(ThemeLibrary library, ThemeElementRow row, JsonObject variant)
    {
        var layout = row.WindowLayout is null ? null : library.WindowLayout(row.WindowLayout);

        if (layout is null)
            return;

        var styles = Styles(layout, row.Style);
        var windows = ThemeLibrary.LayoutWindows(layout);
        var named = windows
            .Where(x => x.Node.Attr("name") is not null)
            .GroupBy(x => x.Node.Attr("name")!)
            .ToDictionary(x => x.Key, x => x.First().Node);
        var container = named.GetValueOrDefault("header_container");
        var title = named.GetValueOrDefault("header_title_text");
        var controls = windows.FirstOrDefault(x => x.Tags.Contains("_CONTROLS"))?.Node;
        var box = variant["layout"] as JsonObject ?? [];

        foreach (
            var key in new[]
            {
                "minWidth",
                "paddingLeft",
                "paddingTop",
                "paddingRight",
                "paddingBottom",
            }
        )
            _ = box.Remove(key);

        box["minHeight"] = ThemeNumbers.Json(
            container is null
                ? layout.Height
                : WindowRect(container).Y + WindowRect(container).Height
        );
        variant["layout"] = box;

        if (title is not null)
        {
            var at = WindowRect(title);
            var top =
                at.Y
                + (
                    ThemeLibrary.WindowVars(title).GetValueOrDefault("margins")
                        is Dictionary<string, string?> margins
                        ? ThemeNumbers.Parse(margins.GetValueOrDefault("top") ?? "0")
                        : 0
                );

            // `relative_horizontal_scale_center` centres the title across the header whatever its `x`.
            if (ParamsOf(title).Contains("relative_horizontal_scale_center"))
                variant["captionTop"] = ThemeNumbers.Json(top);
            else
                variant["captionAt"] = new JsonObject
                {
                    ["left"] = ThemeNumbers.Json(at.X),
                    ["top"] = ThemeNumbers.Json(top),
                };

            if (title.Attr("background") == "true")
                variant["needsBgChip"] = true;
        }

        if (controls is not null)
            variant["controlsTop"] = ThemeNumbers.Json(WindowRect(controls).Y);

        if (named.GetValueOrDefault("header_button_menu") is { } menu)
            variant["menuButton"] = new JsonObject
            {
                ["variant"] = styles[menu],
                ["left"] = ThemeNumbers.Json(WindowRect(menu).X),
                ["top"] = ThemeNumbers.Json(WindowRect(menu).Y),
            };

        if (named.GetValueOrDefault("header_button_help") is { } help)
            variant["helpButton"] = styles[help];

        // A close button outside the `_CONTROLS` list keeps its own distance to the right edge.
        if (
            named.GetValueOrDefault("header_button_close") is { } close
            && controls is null
            && ParamsOf(close).Contains("relative_horizontal_scale_move")
        )
            variant["closeAt"] = new JsonObject
            {
                ["right"] = ThemeNumbers.Json(
                    layout.Width - (WindowRect(close).X + WindowRect(close).Width)
                ),
                ["top"] = ThemeNumbers.Json(WindowRect(close).Y),
            };
    }

    /// <summary>
    /// Where a frame's layout places its <c>header</c> window (<c>titlebar</c>, at 6, 6 in
    /// <c>habbo_window_layout_frame</c>), as that header variant's margins and height: the header is
    /// in the frame's flow, with the content area below it, and keeps its distance to either side
    /// (<c>relative_horizontal_scale_strech</c>). By the header style each places; each is placed by
    /// the frames of one layout, and the first frame to place it wins.
    /// </summary>
    private static Dictionary<string, JsonObject> HeaderPlacements(
        ThemeLibrary library,
        IEnumerable<ThemeElementRow> frames
    ) => FramePlacements(library, frames, x => x.Tag == "header", PlaceHeader);

    private static JsonObject PlaceHeader(ThemeWindowLayout layout, ThemeXmlNode header)
    {
        var at = WindowRect(header);

        return new JsonObject
        {
            ["marginLeft"] = ThemeNumbers.Json(at.X),
            ["marginTop"] = ThemeNumbers.Json(at.Y),
            ["marginRight"] = ThemeNumbers.Json(layout.Width - (at.X + at.Width)),
            ["height"] = ThemeNumbers.Json(at.Height),
        };
    }

    /// <summary>
    /// Where a frame's layout places its <c>_FRAME_SCALER</c>, as that scaler variant's place over the
    /// frame: against the edges it keeps its distance to (<c>illumina_light_frame</c>'s is a strip
    /// along the bottom, stretched with the frame).
    /// </summary>
    private static Dictionary<string, JsonObject> ScalerPlacements(
        ThemeLibrary library,
        IEnumerable<ThemeElementRow> frames
    ) =>
        FramePlacements(
            library,
            frames,
            x => x.Tag == "scaler",
            (layout, scaler) =>
            {
                var at = WindowRect(scaler);
                var placed = ParamsOf(scaler);
                var box = new JsonObject
                {
                    ["position"] = "absolute",
                    ["right"] = ThemeNumbers.Json(layout.Width - (at.X + at.Width)),
                    ["bottom"] = ThemeNumbers.Json(layout.Height - (at.Y + at.Height)),
                };

                // Along an edge it stretches with, from edge to edge; along the other, as long as the
                // layout makes it (a skinned corner's skin is that size: 15 by 15, 20 by 20).
                if (placed.Contains("relative_horizontal_scale_strech"))
                    box["left"] = ThemeNumbers.Json(at.X);
                else
                    box["width"] = ThemeNumbers.Json(at.Width);

                if (placed.Contains("relative_vertical_scale_strech"))
                    box["top"] = ThemeNumbers.Json(at.Y);
                else
                    box["height"] = ThemeNumbers.Json(at.Height);

                return box;
            }
        );

    /// <summary>
    /// Each frame's <c>content_area</c>, as its margins: from the frame's edges, the top from its
    /// title bar's bottom (the <c>header</c> window or the <c>titlebar</c> container), since the
    /// content follows the title bar in nitro-theme's <c>Frame</c>. By the frame style; frames with the
    /// same margins share the first one's variant.
    /// </summary>
    private static (
        Dictionary<string, JsonObject> Variants,
        Dictionary<string, string> ByFrame
    ) ContentAreas(ThemeLibrary library, IEnumerable<ThemeElementRow> frames)
    {
        var variants = new Dictionary<string, JsonObject>();
        var byFrame = new Dictionary<string, string>();

        foreach (var row in frames)
        {
            var layout = row.WindowLayout is null ? null : library.WindowLayout(row.WindowLayout);
            var windows = layout is null
                ? []
                : ThemeLibrary.LayoutWindows(layout).Select(x => x.Node).ToList();
            var content = windows.FirstOrDefault(x => x.Attr("name") == "content_area");
            var bar = windows.FirstOrDefault(x => x.Tag == "header")
                ?? windows.FirstOrDefault(x => x.Attr("name") == "titlebar");

            if (layout is null || content is null)
                continue;

            var at = WindowRect(content);
            var barBottom = bar is null ? 0 : WindowRect(bar).Y + WindowRect(bar).Height;
            var margins = new JsonObject
            {
                ["marginLeft"] = ThemeNumbers.Json(at.X),
                ["marginTop"] = ThemeNumbers.Json(at.Y - barBottom),
                ["marginRight"] = ThemeNumbers.Json(layout.Width - (at.X + at.Width)),
                ["marginBottom"] = ThemeNumbers.Json(layout.Height - (at.Y + at.Height)),
            };
            var name = variants
                .FirstOrDefault(x => JsonNode.DeepEquals(x.Value["layout"], margins))
                .Key;

            if (name is null)
            {
                name = row.Style;
                variants[name] = new JsonObject { ["layout"] = margins };
            }

            byFrame[row.Style] = name;
        }

        return (variants, byFrame);
    }

    /// <summary>A window each frame's layout places, by the style it is drawn in: the first frame to place a style wins.</summary>
    private static Dictionary<string, JsonObject> FramePlacements(
        ThemeLibrary library,
        IEnumerable<ThemeElementRow> frames,
        Func<ThemeXmlNode, bool> placed,
        Func<ThemeWindowLayout, ThemeXmlNode, JsonObject> place
    )
    {
        var placements = new Dictionary<string, JsonObject>();

        foreach (var row in frames)
        {
            var layout = row.WindowLayout is null ? null : library.WindowLayout(row.WindowLayout);
            var window = layout is null
                ? null
                : ThemeLibrary.LayoutWindows(layout).FirstOrDefault(x => placed(x.Node))?.Node;

            if (layout is not null && window is not null)
                _ = placements.TryAdd(Styles(layout, row.Style)[window], place(layout, window));
        }

        return placements;
    }

    private static HashSet<string> ParamsOf(ThemeXmlNode node) =>
        [
            .. (node.Child("params")?.ChildrenOf("param") ?? []).Select(x =>
                ThemeLibrary.Key(x.Attr("name"))
            ),
        ];

    private static ThemeRect WindowRect(ThemeXmlNode node) =>
        new(
            ThemeNumbers.Parse(node.Attr("x") ?? "0"),
            ThemeNumbers.Parse(node.Attr("y") ?? "0"),
            ThemeNumbers.Parse(node.Attr("width") ?? "0"),
            ThemeNumbers.Parse(node.Attr("height") ?? "0")
        );

    private static JsonObject RectOf(ThemeXmlNode node)
    {
        var rect = WindowRect(node);

        return new JsonObject
        {
            ["x"] = ThemeNumbers.Json(rect.X),
            ["y"] = ThemeNumbers.Json(rect.Y),
            ["width"] = ThemeNumbers.Json(rect.Width),
            ["height"] = ThemeNumbers.Json(rect.Height),
        };
    }

    /// <summary>
    /// The title bar of a frame whose window layout has no <c>header</c> window but places
    /// <c>header_title_text</c> and <c>header_button_close</c> itself (<c>illumina_light_frame</c>):
    /// a header variant with no art (the frame skin is the bar), the title and close button where the
    /// layout pins them, and the bar as tall as its <c>titlebar</c> container.
    /// </summary>
    private static (JsonObject Variant, JsonObject Cascade)? DeriveTitlebar(
        ThemeLibrary library,
        ThemeElementRow row
    )
    {
        var layout = row.WindowLayout is null ? null : library.WindowLayout(row.WindowLayout);
        var windows = layout is null
            ? []
            : ThemeLibrary.LayoutWindows(layout).Select(x => x.Node).ToList();
        var title = windows.FirstOrDefault(x => x.Attr("name") == "header_title_text");

        if (layout is null || title is null || windows.Any(x => x.Tag == "header"))
            return null;

        var bar = windows.FirstOrDefault(x => x.Attr("name") == "titlebar");
        var close = windows.FirstOrDefault(x => x.Attr("name") == "header_button_close");
        var menu = windows.FirstOrDefault(x => x.Attr("name") == "header_button_menu");
        var vars = ThemeLibrary.WindowVars(title);
        var at = WindowRect(title);
        // Down to the bar's bottom: a modal's bar sits under the 40px band its title is in.
        var barBottom = bar is null ? at.Y + at.Height : WindowRect(bar).Y + WindowRect(bar).Height;
        var variant = new JsonObject
        {
            ["layout"] = new JsonObject
            {
                ["minHeight"] = ThemeNumbers.Json(barBottom),
                ["padding"] = 0,
            },
        };

        // `relative_horizontal_scale_center` centres the title across the frame whatever its `x`.
        if (ParamsOf(title).Contains("relative_horizontal_scale_center"))
            variant["captionTop"] = ThemeNumbers.Json(at.Y);
        else
            variant["captionAt"] = new JsonObject
            {
                ["left"] = ThemeNumbers.Json(at.X),
                ["top"] = ThemeNumbers.Json(at.Y),
            };

        if (menu is not null)
            variant["menuButton"] = new JsonObject
            {
                ["variant"] = Styles(layout, row.Style)[menu],
                ["left"] = ThemeNumbers.Json(WindowRect(menu).X),
                ["top"] = ThemeNumbers.Json(WindowRect(menu).Y),
            };

        if (vars.GetValueOrDefault("text_style") is string { Length: > 0 } textStyle)
            variant["textStyle"] = textStyle;

        if (
            vars.GetValueOrDefault("text_color") is string { Length: > 0 } textColor
            && ThemeXml.HexColor(textColor) is { } color
        )
            variant["textColor"] = color;

        var cascade = new JsonObject();

        if (close is not null)
        {
            var box = WindowRect(close);

            // `relative_horizontal_scale_move` keeps its distance to the right edge; the rest, to the left.
            if (ParamsOf(close).Contains("relative_horizontal_scale_move"))
                variant["closeAt"] = new JsonObject
                {
                    ["right"] = ThemeNumbers.Json(layout.Width - (box.X + box.Width)),
                    ["top"] = ThemeNumbers.Json(box.Y),
                };

            cascade["closeButton"] = Styles(layout, row.Style)[close];
        }

        return (variant, cascade);
    }

    /// <summary>The derived fields with the rule's <c>set</c> over them, <c>layout</c> key by key, then the rule's <c>unset</c> taken away.</summary>
    private static JsonObject ApplyRule(JsonObject derived, JsonObject? rule)
    {
        var set = rule?["set"] as JsonObject;
        var variant = ThemeJson.Copy(derived);

        ThemeJson.Assign(variant, set);

        if (derived["layout"] is JsonObject || set?["layout"] is JsonObject)
        {
            var layout = new JsonObject();

            ThemeJson.Assign(layout, derived["layout"] as JsonObject);
            ThemeJson.Assign(layout, set?["layout"] as JsonObject);
            variant["layout"] = layout;
        }

        foreach (var path in Strings(rule?["unset"]))
        {
            var parts = path.Split('.');
            var (field, key) = (parts[0], parts.Length > 1 ? parts[1] : "");

            if (key.Length > 0 && variant[field] is JsonObject inner)
                _ = inner.Remove(key);
            else if (key.Length == 0)
                _ = variant.Remove(field);
        }

        if (variant["layout"] is JsonObject { Count: 0 })
            _ = variant.Remove("layout");

        return variant;
    }

    /// <summary>A cascade rule's <c>unset</c> taken out of a cascade.</summary>
    private static void Unset(JsonObject cascade, JsonObject? rule)
    {
        foreach (var child in Strings(rule?["unset"]))
            _ = cascade.Remove(child);
    }

    private static IEnumerable<string> Strings(JsonNode? array) =>
        array is JsonArray list
            ? list.Select(x =>
                x is JsonValue value && value.TryGetValue<string>(out var text)
                    ? text
                    : x?.ToJsonString() ?? "null"
            )
            : [];

    /// <summary>JavaScript's truthiness of a JSON value.</summary>
    private static bool Truthy(JsonNode? node) =>
        node switch
        {
            null => false,
            JsonValue value when value.TryGetValue<bool>(out var flag) => flag,
            JsonValue value when value.TryGetValue<string>(out var text) => text.Length > 0,
            JsonValue value when value.TryGetValue<double>(out var number) => number != 0
                && !double.IsNaN(number),
            _ => true,
        };

    /// <summary>The rows of one element type, by style: a later row of a style in the place of the first.</summary>
    private static Dictionary<string, ThemeElementRow> RowsByStyle(
        List<ThemeElementRow> rows,
        string? type
    )
    {
        var byStyle = new Dictionary<string, ThemeElementRow>();

        foreach (var row in rows.Where(x => x.Type == type))
            byStyle[row.Style] = row;

        return byStyle;
    }

    /// <summary>
    /// An object's keys in the order JavaScript walks them (<see cref="JsOrder"/>): the order
    /// variants are built in decides which of two sprites of one name is kept.
    /// </summary>
    public static IEnumerable<string> JsKeys(JsonObject obj) => JsOrder(obj.Select(x => x.Key));

    /// <summary>Keys in the order JavaScript walks an object's: the integer-like keys (<c>"0"</c>, <c>"100"</c>) ascending, then the rest as given.</summary>
    private static IEnumerable<string> JsOrder(IEnumerable<string> keys)
    {
        var list = keys.ToList();
        var indices = list.Where(IsArrayIndex)
            .OrderBy(x => uint.Parse(x, System.Globalization.CultureInfo.InvariantCulture));

        return indices.Concat(list.Where(x => !IsArrayIndex(x)));
    }

    private static bool IsArrayIndex(string key) =>
        ArrayIndex().IsMatch(key)
        && uint.TryParse(key, System.Globalization.CultureInfo.InvariantCulture, out var value)
        && value < uint.MaxValue;

    [GeneratedRegex(@"^(0|[1-9][0-9]*)\z")]
    private static partial Regex ArrayIndex();

    [GeneratedRegex(@"^icon_([0-9]+)\z")]
    private static partial Regex IconName();
}
