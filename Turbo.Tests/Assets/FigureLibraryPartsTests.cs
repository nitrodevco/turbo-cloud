using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Turbo.Assets.Conversion;
using Turbo.Assets.Nitro;
using Xunit;

namespace Turbo.Tests.Assets;

/// <summary>
/// The parts a clothing library draws, read from its pictures' names, and the library renamed to
/// the numbers the hotel knows those parts by.
/// </summary>
public sealed class FigureLibraryPartsTests
{
    private const string LIBRARY = "shirt_U_mine";

    private const string DATA = """
        {"type":"shirt_U_mine","assets":[
          {"name":"h_std_ch_77_0_0","x":1,"y":2},
          {"name":"h_std_ch_77_4_0","source":"h_std_ch_77_0_0","flipH":true},
          {"name":"sh_std_ls_77_2_0"},
          {"name":"h_std_ch_78_0_0"},
          {"name":"h_std_ss_s03_0_0"},
          {"name":"shirt_U_mine_icon"}],
         "aliases":[{"name":"h_wlk_ch_77_0_1","link":"h_std_ch_77_0_0"},{"name":"h_std_rs_80_0_0","link":"sh_std_ls_77_2_0"}]}
        """;

    private const string SHEET = """
        {"frames":{
          "shirt_U_mine_h_std_ch_77_0_0":{"frame":{"x":0,"y":0,"w":1,"h":1},"filename":"h_std_ch_77_0_0"},
          "sh_std_ls_77_2_0":{"frame":{"x":1,"y":0,"w":1,"h":1}},
          "shirt_U_mine_h_std_ch_78_0_0":{"frame":{"x":2,"y":0,"w":1,"h":1}}},
         "meta":{"image":"shirt_U_mine.png"}}
        """;

    private static NitroBundle Bundle(string data = DATA, string sheet = SHEET) =>
        NitroBundle.Create(
            new Dictionary<string, byte[]>
            {
                [$"{LIBRARY}.json"] = Encoding.UTF8.GetBytes(data),
                [$"{LIBRARY}.png"] = [1, 2, 3],
                [$"{LIBRARY}_spritesheet.json"] = Encoding.UTF8.GetBytes(sheet),
            }
        );

    [Fact]
    public void the_parts_are_those_its_pictures_and_their_other_names_are_for_each_once()
    {
        // A name whose number is none (s03) and one that is no part's (the icon) give nothing.
        FigureLibraryParts
            .Read(Bundle(), LIBRARY)
            .Should()
            .Equal(("ch", 77), ("ls", 77), ("ch", 78), ("rs", 80));
    }

    [Fact]
    public void assets_kept_as_a_table_are_read_by_their_keys()
    {
        var bundle = Bundle(
            """{"assets":{"h_std_ha_5_0_0":{"x":1},"h_std_ha_5_1_0":{"source":"h_std_ha_5_0_0"}}}"""
        );

        FigureLibraryParts.Read(bundle, LIBRARY).Should().Equal(("ha", 5));

        var renamed = FigureLibraryParts.Renumber(
            bundle,
            LIBRARY,
            new Dictionary<(string, int), int> { [("ha", 5)] = 900 }
        );
        var assets = renamed.AssetData(LIBRARY)!["assets"]!.AsObject();

        assets.Select(x => x.Key).Should().Equal("h_std_ha_900_0_0", "h_std_ha_900_1_0");
        assets["h_std_ha_900_1_0"]!["source"]!.GetValue<string>().Should().Be("h_std_ha_900_0_0");
    }

    [Fact]
    public void a_moved_part_is_renamed_wherever_the_client_finds_its_picture()
    {
        var renamed = FigureLibraryParts.Renumber(
            Bundle(),
            LIBRARY,
            new Dictionary<(string, int), int> { [("ch", 77)] = 3001, [("ls", 77)] = 3001 }
        );
        var data = renamed.AssetData(LIBRARY)!;

        data["assets"]!
            .AsArray()
            .Select(x => x!["name"]!.GetValue<string>())
            .Should()
            .Equal(
                "h_std_ch_3001_0_0",
                "h_std_ch_3001_4_0",
                "sh_std_ls_3001_2_0",
                // Another part of the same type, and what is no part's, stay as they are.
                "h_std_ch_78_0_0",
                "h_std_ss_s03_0_0",
                "shirt_U_mine_icon"
            );
        data["assets"]![1]!["source"]!.GetValue<string>().Should().Be("h_std_ch_3001_0_0");
        data["assets"]![0]!["x"]!.GetValue<int>().Should().Be(1);
        data["aliases"]!
            .AsArray()
            .Select(x => (x!["name"]!.GetValue<string>(), x["link"]!.GetValue<string>()))
            .Should()
            .Equal(
                ("h_wlk_ch_3001_0_1", "h_std_ch_3001_0_0"),
                ("h_std_rs_80_0_0", "sh_std_ls_3001_2_0")
            );

        // The sheet's frames, with the library's name still before those that had it.
        var frames = JsonNode.Parse(renamed.Files[$"{LIBRARY}_spritesheet.json"])![
            "frames"
        ]!.AsObject();

        frames
            .Select(x => x.Key)
            .Should()
            .Equal(
                "shirt_U_mine_h_std_ch_3001_0_0",
                "sh_std_ls_3001_2_0",
                "shirt_U_mine_h_std_ch_78_0_0"
            );
        frames["shirt_U_mine_h_std_ch_3001_0_0"]!["filename"]!
            .GetValue<string>()
            .Should()
            .Be("h_std_ch_3001_0_0");

        // Its picture and its files' order are untouched, and what it reads as now is the new parts.
        renamed.Files.Keys.Should().Equal(Bundle().Files.Keys);
        renamed.Files[$"{LIBRARY}.png"].Should().Equal(1, 2, 3);
        FigureLibraryParts
            .Read(renamed, LIBRARY)
            .Should()
            .Equal(("ch", 3001), ("ls", 3001), ("ch", 78), ("rs", 80));
    }

    [Fact]
    public void a_library_with_nothing_moved_is_the_same_bundle()
    {
        var bundle = Bundle();

        FigureLibraryParts
            .Renumber(bundle, LIBRARY, new Dictionary<(string, int), int>())
            .Should()
            .BeSameAs(bundle);
        FigureLibraryParts
            .Renumber(bundle, LIBRARY, new Dictionary<(string, int), int> { [("ha", 1)] = 2 })
            .Should()
            .BeSameAs(bundle);
    }
}
