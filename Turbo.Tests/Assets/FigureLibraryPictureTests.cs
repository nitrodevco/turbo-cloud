using FluentAssertions;
using Turbo.Assets.Conversion;
using Xunit;
using static Turbo.Tests.Assets.FurnitureIconTests;

namespace Turbo.Tests.Assets;

/// <summary>What staff see of a clothing bundle before the hotel has it: its own pictures, put together.</summary>
public sealed class FigureLibraryPictureTests
{
    [Fact]
    public void A_bundles_parts_are_drawn_facing_the_viewer_the_later_over_the_earlier()
    {
        // Red faces the viewer and white away; blue is a pixel to the right, and green covers it.
        var shirt = Bundle(
            "shirt",
            """
            {"type":"shirt","assets":[
              {"name":"h_std_ch_1_7_0","x":0,"y":0},{"name":"h_std_ch_1_3_0","x":0,"y":0},
              {"name":"h_std_ls_1_3_0","x":-1,"y":0},{"name":"h_std_ch_2_3_0","x":-1,"y":0}]}
            """,
            ["h_std_ch_1_7_0", "h_std_ch_1_3_0", "h_std_ls_1_3_0", "h_std_ch_2_3_0"],
            [0xFFFFFFFF, 0xFF0000FF, 0x0000FFFF, 0x00FF00FF]
        );

        var layer = FigureLibraryPicture.Draw(shirt, "shirt", [("ch", 1), ("ls", 1)])!;

        (layer.Width, layer.Height).Should().Be((2, 1));
        Pixel(layer, 0, 0).Should().Be(0xFF0000FF);
        Pixel(layer, 1, 0).Should().Be(0x0000FFFF);

        var whole = FigureLibraryPicture.Draw(shirt, "shirt", [("ch", 1), ("ls", 1), ("ch", 2)])!;

        Pixel(whole, 1, 0).Should().Be(0x00FF00FF);
        FigureLibraryPicture.Draw(shirt, "shirt", [("hr", 5)]).Should().BeNull();
    }
}
