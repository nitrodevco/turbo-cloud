using System.Collections.Concurrent;
using System.IO.Compression;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Turbo.Plugins;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Plugins.Content;
using Turbo.Testing;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Plugins;

/// <summary>
/// Plugins with grains of their own (docs/grains.md): the server registers them as it starts, runs
/// them over the plugin's services while the plugin runs, and keeps changed code waiting for a
/// restart. Each test runs a real silo, started as the server starts its own.
/// </summary>
public sealed class PluginGrainTests : IAsyncDisposable
{
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "turbo-plugin-grains-" + Guid.NewGuid().ToString("N")
    );

    // What the plugins saved, which outlives them as a database does.
    private readonly ConcurrentDictionary<string, int> _saved = new();
    private readonly List<PluginGrainServer> _servers = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        foreach (var server in _servers)
            await server.DisposeAsync();

        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task A_grain_runs_over_the_plugins_services_and_saves_as_the_plugin_stops()
    {
        PluginBuilder.WriteRequiringRestart(_folder, "count", PluginGrainServer.Counter("Count"));

        var server = await StartAsync();

        server.Loaded("count");
        (await server.AddAsync("count", "a")).Should().Be(1);
        (await server.AddAsync("count", "a")).Should().Be(2);
        (await server.AddAsync("count", "b")).Should().Be(1);
        _saved.Should().BeEmpty("a grain saves as it deactivates");

        var stale = server.Adders["count"];

        await server.Plugins.UnloadAllAsync(Ct);

        _saved
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, int> { ["a"] = 2, ["b"] = 1 },
                "its services were still there"
            );

        var call = () => stale("a");

        (await call.Should().ThrowAsync<Exception>())
            .Which.ToString()
            .Should()
            .Contain("The plugin count is not running");

        // On again, in the same server: the same code over new services.
        await server.Plugins.LoadAllAsync(ct: Ct);
        server.Loaded("count");
        (await server.AddAsync("count", "a")).Should().Be(3);
        server.Log.AtLeast(LogLevel.Warning).Should().BeEmpty();
    }

    [Fact]
    public async Task Changed_code_waits_for_a_restart_while_the_version_running_goes_on()
    {
        PluginBuilder.WriteRequiringRestart(_folder, "count", PluginGrainServer.Counter("Count"));

        var server = await StartAsync();

        (await server.AddAsync("count", "a")).Should().Be(1);

        PluginBuilder.WriteRequiringRestart(
            _folder,
            "count",
            PluginGrainServer.Counter("Count", step: 10),
            "2.0.0"
        );
        await server.Plugins.LoadChangedAsync(Ct);

        var waiting = server.Loaded("count");

        waiting.Version.Should().Be("1.0.0");
        waiting.WaitingVersion.Should().Be("2.0.0");
        server.Plugins.WaitingForRestart.Should().Equal("count 2.0.0");
        (await server.AddAsync("count", "a")).Should().Be(2, "it was not stopped");

        await server.DisposeAsync();
        server = await StartAsync();

        var restarted = server.Loaded("count");

        restarted.Version.Should().Be("2.0.0");
        restarted.WaitingVersion.Should().BeNull();
        (await server.AddAsync("count", "a")).Should().Be(12);
    }

    [Fact]
    public async Task What_is_not_code_reloads_without_a_restart()
    {
        PluginBuilder.WriteRequiringRestart(_folder, "count", PluginGrainServer.Counter("Count"));

        var server = await StartAsync();

        (await server.AddAsync("count", "a")).Should().Be(1);

        // The same sources under another version, as a release that changes texts is.
        PluginBuilder.WriteRequiringRestart(
            _folder,
            "count",
            PluginGrainServer.Counter("Count"),
            "1.0.1"
        );
        await server.Plugins.LoadChangedAsync(Ct);

        var plugin = server.Loaded("count");

        plugin.Version.Should().Be("1.0.1");
        plugin.WaitingVersion.Should().BeNull();
        (await server.AddAsync("count", "a")).Should().Be(2, "it saved and read its state");
    }

    [Fact]
    public async Task The_setting_is_what_waits_for_a_restart_with_or_without_grains()
    {
        PluginBuilder.Write(_folder, "plain", Plain(1));

        var server = await StartAsync();

        // Without it, changed code is swapped in.
        PluginBuilder.Write(_folder, "plain", Plain(2));
        await server.Plugins.LoadChangedAsync(Ct);
        server.Loaded("plain").WaitingVersion.Should().BeNull();

        // Saying it is a change that waits, and so is changed code from then on.
        PluginBuilder.WriteRequiringRestart(_folder, "plain", Plain(2), "2.0.0");
        await server.Plugins.LoadChangedAsync(Ct);
        server.Loaded("plain").Version.Should().Be("1.0.0");
        server.Plugins.WaitingForRestart.Should().Equal("plain 2.0.0");

        await server.DisposeAsync();
        server = await StartAsync();
        server.Loaded("plain").Version.Should().Be("2.0.0");

        PluginBuilder.WriteRequiringRestart(_folder, "plain", Plain(3), "3.0.0");
        await server.Plugins.LoadChangedAsync(Ct);
        server.Loaded("plain").Version.Should().Be("2.0.0");
        server.Plugins.WaitingForRestart.Should().Equal("plain 3.0.0");

        // So is taking it out again: the server holds the code it started with.
        PluginBuilder.Write(_folder, "plain", Plain(2));
        await server.Plugins.LoadChangedAsync(Ct);
        server.Loaded("plain").Version.Should().Be("2.0.0");
        server.Plugins.WaitingForRestart.Should().Equal("plain 1.0.0");

        static string Plain(int value) =>
            $"public static class Plain {{ public const int VALUE = {value}; }}";
    }

    [Fact]
    public async Task New_code_that_does_not_compile_says_so_at_once_and_leaves_the_plugin_running()
    {
        PluginBuilder.WriteRequiringRestart(_folder, "count", PluginGrainServer.Counter("Count"));

        var server = await StartAsync();

        PluginBuilder.WriteRequiringRestart(
            _folder,
            "count",
            "public class Broken { int x = ; }",
            "2.0.0"
        );
        await server.Plugins.LoadChangedAsync(Ct);

        var plugin = server.Plugins.Snapshot().Single();

        plugin.State.Should().Be(PluginStateType.Failed);
        plugin.Error.Should().Contain("server/Plugin.cs(1,");
        plugin.WaitingVersion.Should().BeNull("a restart would not start it either");
        (await server.AddAsync("count", "a")).Should().Be(1);
    }

    [Fact]
    public async Task A_dependency_that_reloads_takes_the_plugin_with_it_and_back()
    {
        PluginBuilder.Write(
            _folder,
            "base",
            "public static class Base { public const int A = 1; }"
        );
        PluginBuilder.WriteRequiringRestart(
            _folder,
            "count",
            PluginGrainServer.Counter("Count"),
            dependsOn: "base"
        );

        var server = await StartAsync();

        (await server.AddAsync("count", "a")).Should().Be(1);

        PluginBuilder.Write(
            _folder,
            "base",
            "public static class Base { public const int A = 2; }"
        );
        await server.Plugins.LoadChangedAsync(Ct);

        server.Loaded("base");
        server.Loaded("count").WaitingVersion.Should().BeNull();
        (await server.AddAsync("count", "a")).Should().Be(2);
    }

    /// <summary>
    /// Orleans names a grain by its class name and does not start with two of one name; the
    /// hotel's own PlayerGrain is in this silo too, as in a server's.
    /// </summary>
    [Fact]
    public async Task Two_plugins_and_the_hotel_may_have_grains_of_one_name()
    {
        typeof(Turbo.Players.PlayerModule).Assembly.Should().NotBeNull("its grains are loaded");
        PluginBuilder.WriteRequiringRestart(_folder, "one", PluginGrainServer.Counter("Player"));
        PluginBuilder.WriteRequiringRestart(
            _folder,
            "two",
            PluginGrainServer.Counter("Player", step: 5)
        );

        var server = await StartAsync();

        server.Loaded("one");
        server.Loaded("two");
        (await server.AddAsync("one", "x")).Should().Be(1);
        (await server.AddAsync("two", "y")).Should().Be(5);
    }

    [Theory]
    [InlineData(
        "public interface IMineGrain : Orleans.IGrainWithStringKey;",
        "IMineGrain is a grain"
    )]
    [InlineData("public sealed class MineGrain : Orleans.Grain;", "MineGrain is a grain")]
    public async Task A_grain_the_manifest_does_not_say_is_refused(string source, string reason)
    {
        PluginBuilder.Write(_folder, "sample", source);

        var server = await StartAsync();
        var plugin = server.Plugins.Snapshot().Single();

        plugin.State.Should().Be(PluginStateType.Rejected);
        plugin
            .Error.Should()
            .Contain("server/Plugin.cs(1,")
            .And.Contain("TPP007")
            .And.Contain("\"RequiresRestart\": true")
            .And.Contain(reason);
    }

    [Fact]
    public async Task A_grain_of_one_of_the_hotels_interfaces_is_refused()
    {
        PluginBuilder.WriteRequiringRestart(
            _folder,
            "sample",
            "public abstract class MineGrain : Orleans.Grain, Turbo.Primitives.Players.Grains.IPlayerGrain;"
        );

        var server = await StartAsync();
        var plugin = server.Plugins.Snapshot().Single();

        plugin.State.Should().Be(PluginStateType.Rejected);
        plugin.Error.Should().Contain("TPP008").And.Contain("IPlayerGrain");
    }

    [Fact]
    public async Task A_grain_that_does_not_deactivate_in_time_is_left_behind()
    {
        PluginBuilder.WriteRequiringRestart(
            _folder,
            "count",
            PluginGrainServer.Counter("Count", deactivateMs: 5000)
        );

        var server = await StartAsync(grainStopWaitMs: 100);

        await server.AddAsync("count", "a");
        await server.Plugins.UnloadAllAsync(Ct);

        server
            .Log.AtLeast(LogLevel.Warning)
            .Should()
            .ContainSingle()
            .Which.Message.Should()
            .StartWith("1 grains of plugin count did not deactivate within");
    }

    [Fact]
    public async Task The_panel_is_told_what_starts_at_the_restart()
    {
        PluginBuilder.WriteRequiringRestart(_folder, "off", PluginGrainServer.Counter("Off"));
        new PluginStateFile(_folder).SetDisabled("off", true);

        var server = await StartAsync();
        var on = await server.Administration.SetEnabledAsync("off", true, Ct);

        on!.Ok.Should().BeTrue();
        on.Message.Should()
            .Be("Turned off on. It requires a restart, so 1.0.0 starts when the server restarts.");
        on.Plugin!.State.Should().Be(PluginStateType.NotLoaded);

        // Installed while the server runs, then again before the restart.
        var installed = await InstallAsync(
            server,
            "count",
            PluginGrainServer.Counter("Count"),
            "1.0.0"
        );

        installed.Ok.Should().BeTrue();
        installed
            .Message.Should()
            .Be(
                "Installed count 1.0.0. It requires a restart, so 1.0.0 starts when the server restarts."
            );

        await server.DisposeAsync();
        server = await StartAsync();
        server.Loaded("off");
        server.Loaded("count");

        var updated = await InstallAsync(
            server,
            "count",
            PluginGrainServer.Counter("Count", step: 2),
            "2.0.0"
        );

        updated
            .Message.Should()
            .Be(
                "Installed count 2.0.0. It requires a restart, so 2.0.0 starts when the server restarts; 1.0.0 runs until then."
            );
        (await server.Administration.RescanAsync(Ct))
            .Message.Should()
            .Contain("count: It requires a restart, so 2.0.0 starts when the server restarts");

        // The version running can be gone back to: its code is still what the silo has.
        server.Administration.VersionsOf("count").Should().Equal("1.0.0");

        var back = await server.Administration.RollbackAsync(
            "count",
            "1.0.0",
            _ => null,
            new PluginContentOptions(1),
            Ct
        );

        back!.Message.Should().Be("Rolled count back to 1.0.0.");
        server.Loaded("count").WaitingVersion.Should().BeNull();
        (await server.AddAsync("count", "a")).Should().Be(1);

        // An update that does not compile is put back, as any plugin's is.
        var broken = await InstallAsync(
            server,
            "count",
            "public class Broken { int x = ; }",
            "3.0.0"
        );

        broken.Ok.Should().BeFalse();
        broken.Message.Should().Contain("Put back 1.0.0.");
        server.Loaded("count").Version.Should().Be("1.0.0");
    }

    [Fact]
    public async Task The_test_hotel_runs_a_plugins_grains_and_loads_changed_ones()
    {
        await using var hotel = TestHotel.Create();
        var adders = new ConcurrentDictionary<string, Func<string, Task<int>>>();

        hotel.Replace(adders).Replace(_saved);
        PluginBuilder.WriteRequiringRestart(_folder, "count", PluginGrainServer.Counter("Count"));
        await hotel.LoadAsync(Path.Combine(_folder, "count"), ct: Ct);

        (await adders["count"]("a")).Should().Be(1);

        PluginBuilder.WriteRequiringRestart(
            _folder,
            "count",
            PluginGrainServer.Counter("Count", step: 10),
            "2.0.0"
        );
        await hotel.LoadAsync(Path.Combine(_folder, "count"), ct: Ct);

        (await adders["count"]("a")).Should().Be(11, "a load in a test is a server's start");

        await hotel.UnloadAsync("count", Ct);
        _saved["a"].Should().Be(11);
    }

    /// <summary>
    /// Orleans finds a type by its assembly's name and takes the last loaded: a hotel's test run
    /// holds a plugin more than once, and each silo runs its own.
    /// </summary>
    [Fact]
    public async Task Two_silos_in_one_process_each_run_their_own_copy_of_a_plugin()
    {
        PluginBuilder.WriteRequiringRestart(_folder, "copied", PluginGrainServer.Counter("Copied"));

        PluginGrainServer? second = null;
        var first = await StartAsync(whileStarting: async () =>
        {
            PluginBuilder.WriteRequiringRestart(
                _folder,
                "copied",
                PluginGrainServer.Counter("Copied", step: 10)
            );
            second = await StartAsync();
            PluginBuilder.WriteRequiringRestart(
                _folder,
                "copied",
                PluginGrainServer.Counter("Copied")
            );
        });

        (await first.AddAsync("copied", "a")).Should().Be(1);
        (await second!.AddAsync("copied", "b")).Should().Be(10);
        (await first.AddAsync("copied", "a")).Should().Be(2);
    }

    private async Task<PluginGrainServer> StartAsync(
        int? grainStopWaitMs = null,
        Func<Task>? whileStarting = null
    )
    {
        var server = await PluginGrainServer.StartAsync(
            _folder,
            _saved,
            grainStopWaitMs,
            whileStarting
        );

        _servers.Add(server);

        return server;
    }

    private static async Task<PluginActionResult> InstallAsync(
        PluginGrainServer server,
        string key,
        string source,
        string version
    )
    {
        var made = Path.Combine(Path.GetTempPath(), "turbo-made-" + Guid.NewGuid().ToString("N"));

        try
        {
            PluginBuilder.WriteRequiringRestart(made, key, source, version);

            using var package = new MemoryStream();

            await ZipFile.CreateFromDirectoryAsync(Path.Combine(made, key), package, Ct);
            package.Position = 0;

            return await server.Administration.InstallAsync(
                package,
                _ => null,
                new PluginContentOptions(1),
                Ct
            );
        }
        finally
        {
            Directory.Delete(made, recursive: true);
        }
    }
}
