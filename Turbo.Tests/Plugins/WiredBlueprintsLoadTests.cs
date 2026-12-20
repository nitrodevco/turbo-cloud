using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Plugins;
using Turbo.Plugins.Configuration;
using Turbo.Primitives.Plugins;
using Turbo.Runtime.AssemblyProcessing;
using Xunit;

namespace Turbo.Tests.Plugins;

/// <summary>
/// <c>docs/examples/wired-blueprints</c> is a source-only plugin: a hotel compiles it against what
/// a plugin may reference, which this project (referencing everything) would not notice it
/// stepping outside of.
/// </summary>
public sealed class WiredBlueprintsLoadTests : IDisposable
{
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "turbo-wired-blueprints-example-" + Guid.NewGuid().ToString("N")
    );

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task The_example_compiles_from_its_sources_and_loads()
    {
        var example = Path.Combine(RepositoryRoot(), "docs", "examples", "wired-blueprints");
        var target = Path.Combine(_folder, "wiredblueprints");

        Directory.CreateDirectory(Path.Combine(target, "server"));
        File.Copy(Path.Combine(example, "manifest.json"), Path.Combine(target, "manifest.json"));

        foreach (var file in Directory.EnumerateFiles(Path.Combine(example, "server"), "*.cs"))
            File.Copy(file, Path.Combine(target, "server", Path.GetFileName(file)));

        var manager = new PluginManager(
            new ServiceCollection().BuildServiceProvider(),
            new AssemblyProcessor([]),
            Options.Create(new PluginConfig { PluginFolderPath = _folder }),
            NullLogger<PluginManager>.Instance
        );

        await manager.LoadAllAsync(ct: Ct);

        var status = manager.Snapshot().Single();
        status.State.Should().Be(PluginStateType.Loaded, status.Error);

        await manager.UnloadAllAsync(Ct);
    }

    private static string RepositoryRoot()
    {
        for (
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            dir is not null;
            dir = dir.Parent
        )
            if (File.Exists(Path.Combine(dir.FullName, "Turbo.Cloud.sln")))
                return dir.FullName;

        throw new InvalidOperationException("Turbo.Cloud.sln was not found above the tests.");
    }
}
