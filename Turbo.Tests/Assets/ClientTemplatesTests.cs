using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Turbo.Assets.Hab;
using Turbo.Habbo.Client;
using Xunit;

namespace Turbo.Tests.Assets;

public sealed class ClientTemplatesTests
{
    /// <summary>A scrollable list is a composite window: its template carries the window layout it is built from, of its own style.</summary>
    [Fact]
    public void A_template_carries_the_window_layout_of_each_style_its_lists_have()
    {
        static (string, string, byte[]) Xml(string name, string xml) =>
            (name, "text/xml", Encoding.UTF8.GetBytes(xml));

        static string Parts(int list, int scrollbar) =>
            $"""<layout name="list" width="40" height="40"><window><itemlist_vertical name="_ITEMLIST" width="{list}" height="40"/><scrollbar_vertical name="_SCROLLBAR" x="{list}" width="{scrollbar}" height="40"/></window></layout>""";

        var windowManager = HabLibrary.Read(
            NitroConverterTests.Hab(
                Xml(
                    "habbo_element_description_xml",
                    """<elements><window type="scrollable_itemlist_vertical" style="3" window_layout="ubuntu_xml"/><window type="scrollable_itemlist_vertical" style="100" window_layout="illumina_xml"/></elements>"""
                ),
                Xml("ubuntu_xml", Parts(23, 17)),
                Xml("illumina_xml", Parts(31, 9))
            )
        );
        var navigator = HabLibrary.Read(
            NitroConverterTests.Hab(
                Xml(
                    "navigator_xml",
                    """<layout name="navigator"><window><container name="root"><children><scrollable_itemlist_vertical name="rooms" style="3"/><scrollable_itemlist_vertical name="tags" style="100"/></children></container></window></layout>"""
                )
            )
        );
        var packed = ClientTemplates.Pack("test", [("navigator", navigator)], windowManager);
        var skins = JsonNode.Parse(packed.Bundles["navigator"]["templates.json"])!["templates"]![
            "navigator/navigator_xml"
        ]!["skins"]!.AsObject();

        packed.Problems.Should().BeEmpty();
        skins
            .Select(x => x.Key)
            .Should()
            .BeEquivalentTo("scrollable_itemlist_vertical:3", "scrollable_itemlist_vertical:100");
        PartsOf("scrollable_itemlist_vertical:3")
            .Should()
            .Equal(("_ITEMLIST", 0, 23), ("_SCROLLBAR", 23, 17));
        PartsOf("scrollable_itemlist_vertical:100")
            .Should()
            .Equal(("_ITEMLIST", 0, 31), ("_SCROLLBAR", 31, 9));

        IEnumerable<(string, int, int)> PartsOf(string skin) =>
            skins[skin]!["elements"]!
                .AsArray()
                .Select(x =>
                    (
                        x!["name"]!.GetValue<string>(),
                        x["x"]!.GetValue<int>(),
                        x["width"]!.GetValue<int>()
                    )
                );
    }
}
