using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Database.Context;
using Turbo.Gamedata;
using Turbo.Gamedata.Assets;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Figures;
using Turbo.Primitives.Gamedata;
using Turbo.Tests.Support;

namespace Turbo.Tests.Assets;

/// <summary>
/// A bundle store over a folder of its own under the temp directory, as the server's would be under
/// its content root; the folder goes when the test does. With it, the clothing libraries' parts
/// (<see cref="FigureLibraries"/>), which a sync and an upload both keep before they write a
/// clothing bundle to the store.
/// </summary>
internal sealed class AssetFolder : IDisposable
{
    /// <param name="files">The gamedata files a kept library's parts stale; a fake when the test reads none.</param>
    /// <param name="writes">The lock gamedata writes take turns on, when the test has services that share one.</param>
    public AssetFolder(
        IDbContextFactory<TurboDbContext> db,
        AssetBundleConfig? config = null,
        IGamedataFileService? files = null,
        GamedataWriteLock? writes = null
    )
    {
        ContentRoot = Directory.CreateTempSubdirectory("turbo-assets-").FullName;
        Config = config ?? new AssetBundleConfig();
        Store = new AssetBundleStore(db, Options.Create(Config), new Environment(ContentRoot));
        FigureLibraries = new FigureLibraries(
            db,
            Store,
            files ?? new Fakes().Create<IGamedataFileService>(),
            writes ?? new GamedataWriteLock(),
            NullLogger<FigureLibraries>.Instance
        );
    }

    public string ContentRoot { get; }

    public AssetBundleConfig Config { get; }

    public AssetBundleStore Store { get; }

    public FigureLibraries FigureLibraries { get; }

    public void Dispose()
    {
        if (Directory.Exists(ContentRoot))
            Directory.Delete(ContentRoot, recursive: true);
    }

    private sealed class Environment(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Turbo.Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
