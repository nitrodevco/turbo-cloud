using FluentAssertions;
using Turbo.Primitives.Plugins;
using Turbo.Tests.Support;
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

    private readonly SqliteDb _db = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _db.Dispose();

        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task The_example_compiles_from_its_sources_and_loads()
    {
        var example = Path.Combine(RepositoryRoot(), "docs", "examples", "wired-blueprints");
        var target = Path.Combine(_folder, "wiredblueprints");

        Directory.CreateDirectory(target);
        File.Copy(Path.Combine(example, "manifest.json"), Path.Combine(target, "manifest.json"));

        // The sources alone, folders kept: the manifest takes server/**, the table's migrations included.
        foreach (
            var file in Directory.EnumerateFiles(
                Path.Combine(example, "server"),
                "*.cs",
                SearchOption.AllDirectories
            )
        )
        {
            var copy = Path.Combine(target, Path.GetRelativePath(example, file));

            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }

        var manager = new PluginTestHost(_db, new Fakes()).Manager(_folder);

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
