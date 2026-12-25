using FluentAssertions;
using Turbo.Primitives.ClientModules;
using Xunit;

namespace Turbo.Tests.Plugins;

/// <summary>
/// <see cref="PluginFileAddresses"/>: a plugin's <c>wwwroot/src/&lt;path&gt;</c> is at
/// <c>plugins/&lt;key&gt;/&lt;path&gt;</c> of the hotel's gamedata address, its patch file at
/// <c>patches/&lt;hash&gt;</c> beside them, and a value naming one of its files is read back as its path in <c>wwwroot/src/</c>.
/// </summary>
public sealed class PluginFileAddressesTests
{
    [Fact]
    public void A_plugins_files_are_under_its_key_and_its_patch_file_reads_them_one_folder_up()
    {
        PluginFileAddresses.FilesOf("night").Should().Be("/gamedata/plugins/night/");
        PluginFileAddresses
            .FilesOf("night", "https://gamedata.example.com")
            .Should()
            .Be("https://gamedata.example.com/plugins/night/");
        PluginFileAddresses.SOURCE.Should().Be("src");
        PluginFileAddresses.PATCH_FILE_BASE.Should().Be("../");
    }

    [Theory]
    [InlineData("/gamedata/plugins/night/styles/a.png?v=0123456789abcdef", "styles/a.png")]
    [InlineData("https://example.com/gamedata/plugins/night/styles/a.png", "styles/a.png")]
    [InlineData("https://gamedata.example.com/plugins/night/styles/a.png", "styles/a.png")]
    [InlineData("/gamedata/plugins/night/styles/two%20words.png", "styles/two words.png")]
    public void An_address_of_one_of_its_files_is_read_back_as_its_path_in_src(
        string address,
        string path
    ) => PluginFileAddresses.PathOf("night", address).Should().Be(path);

    [Theory]
    [InlineData("/gamedata/plugins/other/styles/a.png")]
    [InlineData("styles/a.png")]
    [InlineData("https://cdn.example.com/a.png")]
    [InlineData("/gamedata/plugins/night/")]
    public void An_address_that_is_no_file_of_the_plugins_reads_as_none(string address) =>
        PluginFileAddresses.PathOf("night", address).Should().BeNull();
}
