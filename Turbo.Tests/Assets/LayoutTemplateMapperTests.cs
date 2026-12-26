using System.Text.Json.Nodes;
using FluentAssertions;
using Turbo.Assets.Conversion;
using Xunit;

namespace Turbo.Tests.Assets;

public sealed class LayoutTemplateMapperTests
{
    /// <summary>
    /// <c>WindowParser.parseAndConstruct</c> gives a window its <c>style</c>, 0 included, else its
    /// parent's; a root window's parent is 0, the window being built on its own. A window that takes
    /// its parent's says so, so a patch that restyles the parent restyles it too.
    /// </summary>
    [Fact]
    public void A_window_has_its_layouts_style_0_included_else_its_parents()
    {
        var template = LayoutTemplateMapper.Map(
            """
            <layout name="styled" width="50" height="50"><window>
                <frame name="root" style="3"><children>
                    <container name="inherits"><children><text name="deep" /></children></container>
                    <closebutton name="zero" style="0" />
                </children></frame>
                <container name="unstyled" />
            </window></layout>
            """
        )!;
        var elements = template["elements"]!.AsArray();
        var root = elements[0]!.AsObject();
        var inherits = root["children"]![0]!.AsObject();
        var zero = root["children"]![1]!.AsObject();
        var unstyled = elements[1]!.AsObject();

        Style(root).Should().Be(("3", false));
        Style(inherits).Should().Be(("3", true));
        Style(inherits["children"]![0]!.AsObject()).Should().Be(("3", true));
        Style(zero).Should().Be(("0", false));
        Style(unstyled).Should().Be(("0", true));
    }

    /// <summary>
    /// A frame's or bubble's children are placed in its window layout's <c>content_area</c>, each edge of it
    /// under the window's own <c>margin_&lt;edge&gt;</c> variable.
    /// </summary>
    [Fact]
    public void A_frames_content_area_is_its_window_layouts_under_its_own_margins()
    {
        var bubble = LayoutTemplateMapper.ContentMargins(
            LayoutTemplateMapper.Map(
                """
                <layout name="bubble" width="21" height="21"><window><container name="skin" width="21" height="21"><children>
                    <container name="content_area" x="8" y="7" width="5" height="4" />
                </children></container></window></layout>
                """
            )
        );

        bubble.Should().Equal(8, 7, 8, 10);
        Margins("").Should().Equal(8, 7, 8, 10);
        Margins(Margin("top", 12)).Should().Equal(8, 12, 8, 10);
        Margins(Margin("left", 4) + Margin("top", 4) + Margin("right", 4) + Margin("bottom", 4))
            .Should()
            .Equal(4, 4, 4, 4);

        LayoutTemplateMapper.ContentMargins(null).Should().BeNull();
        LayoutTemplateMapper
            .ContentMargins(
                LayoutTemplateMapper.Map(
                    """<layout name="plain"><window><container name="skin" /></window></layout>"""
                )
            )
            .Should()
            .BeNull("it has no content area");

        static string Margin(string edge, int value) =>
            $"""<var key="margin_{edge}" value="{value}" type="int" />""";

        int[] Margins(string variables) =>
            LayoutTemplateMapper.FrameMargins(
                LayoutTemplateMapper.Map(
                    $"""<layout name="menu"><window><bubble width="151" height="100"><variables>{variables}</variables></bubble></window></layout>"""
                )!["elements"]![0]!.AsObject(),
                bubble
            );
    }

    private static (string Style, bool Inherited) Style(JsonObject element) =>
        (element["style"]!.GetValue<string>(), element.ContainsKey("styleInherited"));
}
