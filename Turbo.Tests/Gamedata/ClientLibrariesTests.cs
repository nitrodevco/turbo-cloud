using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Turbo.Assets.Conversion;
using Turbo.Habbo.Client;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>The renderers' own libraries built from what is given them, rather than from a release's as it is: what changes one of their bitmaps or tables builds them so.</summary>
public sealed class ClientLibrariesTests
{
    private static readonly byte[] BITMAP = new RgbaImage(3, 2, new byte[24]).EncodePng();

    [Fact]
    public void The_avatar_library_holds_the_additions_and_the_tables_given()
    {
        var files = ClientLibraries.AvatarRender(
            [("avatar_addition_own", BITMAP)],
            new Dictionary<string, JsonNode> { ["geometry.json"] = new JsonObject { ["a"] = "é" } }
        );

        files
            .Keys.Should()
            .BeEquivalentTo(
                $"{ClientLibraries.AVATAR}.json",
                $"{ClientLibraries.AVATAR}_spritesheet.json",
                $"{ClientLibraries.AVATAR}.png",
                "geometry.json"
            );
        Text(files, "geometry.json").Should().Be("""{"a":"é"}""");
        Text(files, $"{ClientLibraries.AVATAR}.json")
            .Should()
            .Be("""{"type":"habbo-avatar-render-lib","assets":[{"name":"avatar_addition_own"}]}""");
    }

    [Fact]
    public void The_avatar_library_without_additions_has_no_sheet()
    {
        var files = ClientLibraries.AvatarRender([], new Dictionary<string, JsonNode>());

        files.Keys.Should().Equal($"{ClientLibraries.AVATAR}.json");
    }

    [Fact]
    public void The_variable_fx_are_drawn_by_the_tables_given()
    {
        var files = ClientLibraries.Visualization(
            [("variablefx_icon_own", BITMAP), ("variablefx_bar", BITMAP)],
            new JsonObject { ["icons"] = new JsonObject(), ["renderers"] = new JsonArray() }
        );

        Text(files, ClientLibraries.VARIABLE_FX_TABLES)
            .Should()
            .Be("""{"icons":{},"renderers":[]}""");
        JsonNode.Parse(files[$"{ClientLibraries.VISUALIZATION}_spritesheet.json"])!["frames"]!
            .AsObject()
            .Select(x => x.Key)
            .Should()
            .BeEquivalentTo("variablefx_icon_own", "variablefx_bar");
    }

    [Fact]
    public void The_texts_given_are_a_file_a_language()
    {
        var files = ClientLibraries.Localization(
            new Dictionary<string, JsonObject>
            {
                ["fi"] = new() { ["hello"] = "Hei" },
                ["en"] = new() { ["hello"] = "Hello" },
            }
        );

        files
            .Keys.Should()
            .Equal(
                $"{ClientLibraries.LOCALIZATION}.json",
                "DefaultLocalizations_en.json",
                "DefaultLocalizations_fi.json"
            );
        Text(files, "DefaultLocalizations_fi.json").Should().Be("""{"hello":"Hei"}""");
    }

    private static string Text(Dictionary<string, byte[]> files, string name) =>
        Encoding.UTF8.GetString(files[name]);
}
