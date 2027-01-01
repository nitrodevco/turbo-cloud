using System.Collections.Concurrent;
using FluentAssertions;
using Turbo.Primitives.Plugins;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Plugins;

/// <summary>
/// Two plugins with one Orleans alias, which no silo starts with. On its own: while both are loaded,
/// a serializer another test builds from every assembly in the process fails over them too.
/// </summary>
[Collection("Plugin unload")]
public sealed class PluginGrainClashTests : IDisposable
{
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "turbo-plugin-clash-" + Guid.NewGuid().ToString("N")
    );

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task A_plugin_the_silo_could_not_start_with_is_left_out_and_says_why()
    {
        PluginBuilder.WriteRequiringRestart(
            _folder,
            "clash-one",
            PluginGrainServer.Counter("One") + ALIASED
        );
        PluginBuilder.WriteRequiringRestart(
            _folder,
            "clash-two",
            PluginGrainServer.Counter("Two") + ALIASED
        );

        await using var server = await PluginGrainServer.StartAsync(
            _folder,
            new ConcurrentDictionary<string, int>()
        );
        var plugins = server.Plugins.Snapshot();
        var left = plugins.Single(x => x.State != PluginStateType.Loaded);

        left.State.Should().Be(PluginStateType.Failed);
        left.Error.Should().Contain("Orleans cannot start with its grains").And.Contain("receipt");
        left.WaitingVersion.Should().BeNull("a restart would not start it either");
        (await server.AddAsync(plugins.Single(x => x != left).Key, "a")).Should().Be(1);

        // The code left out goes, as an unloaded plugin's does.
        for (var i = 0; i < 100 && IsLoaded(left.Key); i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await Task.Delay(20, Ct);
        }

        IsLoaded(left.Key).Should().BeFalse();
    }

    private static bool IsLoaded(string plugin) =>
        AppDomain
            .CurrentDomain.GetAssemblies()
            .Any(x => x.GetName().Name == $"TurboPlugin.{plugin}");

    private const string ALIASED = """


        [GenerateSerializer, Alias("receipt")]
        public sealed record Receipt([property: Id(0)] int Amount);
        """;
}
