using FluentAssertions;
using Turbo.Primitives.ClientModules;
using Xunit;

namespace Turbo.Tests.Plugins;

/// <summary>
/// <see cref="PluginFileAddresses"/>: a plugin's files are at <c>/gamedata/plugins/&lt;key&gt;/assets/</c>,
/// and a value naming one is read back as its path in the plugin's <c>wwwroot/</c>.
/// </summary>
public sealed class PluginFileAddressesTests
{
    [Fact]
    public void A_plugins_files_are_under_assets_and_its_patches_beside_them()
    {
        PluginFileAddresses.FilesOf("night").Should().Be("/gamedata/plugins/night/assets/");
        PluginFileAddresses.RootOf("night").Should().Be("/gamedata/plugins/night/");
        PluginFileAddresses.PATCH_FILE_BASE.Should().Be("../assets/");
    }

    [Theory]
    [InlineData("/gamedata/plugins/night/assets/styles/a.png?v=0123456789abcdef", "styles/a.png")]
    [InlineData(
        "https://gamedata.example.com/gamedata/plugins/night/assets/styles/a.png",
        "styles/a.png"
    )]
    [InlineData("/gamedata/plugins/night/assets/styles/two%20words.png", "styles/two words.png")]
    public void An_address_of_one_of_its_files_is_read_back_as_its_wwwroot_path(
        string address,
        string path
    ) => PluginFileAddresses.PathOf("night", address).Should().Be(path);

    [Theory]
    [InlineData("/gamedata/plugins/other/assets/styles/a.png")]
    [InlineData("styles/a.png")]
    [InlineData("https://cdn.example.com/a.png")]
    [InlineData("/gamedata/plugins/night/assets/")]
    // The address files had before assets/: no file of it any more.
    [InlineData("/gamedata/plugins/night/styles/a.png?v=1")]
    public void An_address_that_is_no_file_of_the_plugins_reads_as_none(string address) =>
        PluginFileAddresses.PathOf("night", address).Should().BeNull();
}
