using FluentAssertions;
using Turbo.Contracts.Plugins;
using Turbo.Plugins;
using Turbo.Plugins.Configuration;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Plugins;

/// <summary>
/// <c>Turbo.Main check-plugins</c>, which an update asks of the new version: each plugin that is turned on is
/// compiled as it would be loaded, those it would not take are named with why, and one an earlier update was
/// told to go on without does not hold up the next.
/// </summary>
public sealed class PluginCheckTests : IDisposable
{
    private const string GOOD = "namespace Good; public sealed class Thing { }";
    private const string BROKEN = "namespace Broken; public sealed class Thing : NotThere { }";

    private readonly string _folder = Directory.CreateTempSubdirectory("turbo-check-").FullName;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task A_plugin_this_version_would_not_take_is_named_with_why()
    {
        PluginBuilder.Write(_folder, "good", GOOD);
        PluginBuilder.Write(_folder, "broken", BROKEN);
        PluginBuilder.Write(_folder, "newer", GOOD, apiVersion: PluginApi.VERSION + 1);
        Directory.CreateDirectory(Path.Combine(_folder, "no-manifest"));

        var problems = await RunAsync();

        problems.Select(x => x.Key).Should().Equal("broken", "newer", "no-manifest");
        problems[0].Id.Should().Be("broken@1.0.0");
        problems[0].Reason.Should().Contain("NotThere").And.Contain("Plugin.cs");
        problems[1].Reason.Should().Contain("plugin API");
    }

    [Fact]
    public async Task A_plugin_that_is_turned_off_is_not_looked_at()
    {
        PluginBuilder.Write(_folder, "broken", BROKEN);
        new PluginStateFile(_folder).SetDisabled("broken", true);

        (await RunAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task A_problem_an_earlier_check_wrote_down_is_not_new_until_the_plugin_changes()
    {
        var known = Path.Combine(_folder, "known.txt");

        PluginBuilder.Write(_folder, "broken", BROKEN);
        await PluginCheck.WriteAsync(await RunAsync(), known, Ct);
        PluginBuilder.Write(_folder, "other", BROKEN);

        (await PluginCheck.NewAsync(await RunAsync(), known, Ct))
            .Select(x => x.Key)
            .Should()
            .Equal("other");

        PluginBuilder.WriteRequiringRestart(_folder, "broken", BROKEN, version: "2.0.0");

        (await PluginCheck.NewAsync(await RunAsync(), known, Ct))
            .Select(x => x.Id)
            .Should()
            .Equal("broken@2.0.0", "other@1.0.0");
    }

    [Fact]
    public void Its_files_are_options_and_a_setting_reaches_the_host()
    {
        var options = PluginCheckCommandLine.Parse([
            "check-plugins",
            "--known",
            "old.txt",
            "--out",
            "new.txt",
            "--Turbo:X=1",
        ]);

        options.KnownPath.Should().Be("old.txt");
        options.OutPath.Should().Be("new.txt");
        options.Error.Should().BeNull();
        options.HostArgs.Should().Equal("--Turbo:X=1");

        PluginCheckCommandLine
            .Parse(["check-plugins", "--out", "--known"])
            .Error.Should()
            .Contain("needs a file");
    }

    private Task<System.Collections.Immutable.ImmutableArray<PluginProblem>> RunAsync() =>
        PluginCheck.RunAsync(
            new PluginConfig { PluginFolderPath = _folder },
            new CapturingLogger<PluginCheckTests>(),
            Ct
        );
}
