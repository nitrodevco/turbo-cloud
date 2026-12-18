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

    private static (string Style, bool Inherited) Style(JsonObject element) =>
        (element["style"]!.GetValue<string>(), element.ContainsKey("styleInherited"));
}
