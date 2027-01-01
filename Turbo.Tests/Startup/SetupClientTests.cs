using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Turbo.Main.Startup;
using Turbo.Primitives.ClientReleases;
using Turbo.Primitives.ClientReleases.Snapshots;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Settings;
using Turbo.Primitives.Settings.Snapshots;
using Turbo.Tests.ClientReleases;
using Xunit;

namespace Turbo.Tests.Startup;

/// <summary>
/// <c>Turbo.Main setup --client</c>: a hotel that has no client yet is told what to build it from and
/// where to put it, and the running server builds it at its next look. What staff chose stays.
/// </summary>
public sealed class SetupClientTests : IAsyncLifetime
{
    private readonly ClientGitHost _git = new();
    private readonly ClientReleaseHotel _hotel;
    private readonly ServiceProvider _services;
    private readonly string _folder = Directory.CreateTempSubdirectory("turbo-setup-").FullName;
    private readonly List<(string Path, string Value)> _settings = [];

    public SetupClientTests()
    {
        _hotel = new ClientReleaseHotel(_git);
        _hotel.Fakes.Handlers["SaveAsync"] = x =>
        {
            _settings.Add(((string)x.Args[0]!, (string)x.Args[1]!));

            return Task.FromResult<ServerSettingSnapshot>(null!);
        };
        _services = new ServiceCollection()
            .AddSingleton<IClientReleaseService>(_hotel.Service)
            .AddSingleton(_hotel.Fakes.Create<IServerSettings>())
            .BuildServiceProvider();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _git.StartAsync(Ct);
        await _hotel.Protocol.ReloadAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        await _hotel.Service.StopAsync(CancellationToken.None);
        _hotel.Dispose();
        await _git.DisposeAsync();
        Directory.Delete(_folder, recursive: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AHotelWithNoClient_BuildsTheOneItIsGiven(bool deployOnPush)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a shell script stands in for corepack");

        var said = await ApplyAsync(Source() with { DeployOnPush = deployOnPush });

        // scripts/linux/deploy.sh looks for this line.
        said.Should().Contain("The running server builds the client from the branch main");
        _settings.Should().Equal(deployOnPush ? [("Turbo:ClientUpdate:DeployOnPush", "true")] : []);

        (await _hotel.Service.DeployPushedAsync(Ct)).Should().NotBeNull();
        (await _hotel.JobAsync(Ct)).Error.Should().BeNull();
        File.Exists(Path.Combine(_folder, "index.html")).Should().BeTrue();
    }

    [Fact]
    public async Task WhatThePanelHas_Stays()
    {
        _git.Branch("beta");
        await _hotel.AddTargetAsync("play", Ct);
        await _hotel.Service.SaveRepositoryAsync(_git.Edit("beta"), Ct);

        var said = await ApplyAsync(Source() with { DeployOnPush = true });

        said.Should().Contain("from the branch beta");
        (await _hotel.Service.GetRepositoryAsync(Ct))!.Branch.Should().Be("beta");
        (await _hotel.Service.ListTargetsAsync(Ct))
            .Should()
            .ContainSingle()
            .Which.Name.Should()
            .Be("play");
        _settings.Should().BeEmpty();
    }

    /// <summary>A hotel whose client is the panel's already takes its imager over from the scripts.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ItsImager_IsBuiltWithItFromThenOn(bool hasClient)
    {
        if (hasClient)
        {
            await _hotel.AddTargetAsync("play", Ct);
            await _hotel.Service.SaveRepositoryAsync(_git.Edit(), Ct);
        }

        await ApplyAsync(Source() with { Imager = true });

        _settings.Should().Equal(("Turbo:ClientUpdate:BuildImager", "true"));
    }

    [Fact]
    public async Task ARepositoryThatCannotBeRead_IsSaid_AndTheFolderIsKept()
    {
        _git.Token = "private";

        var refused = await this.Invoking(x => x.ApplyAsync(Source()))
            .Should()
            .ThrowAsync<ArgumentException>();

        refused.Which.Message.Should().Contain("private").And.Contain("admin panel");
        (await _hotel.Service.ListTargetsAsync(Ct))
            .Should()
            .ContainSingle()
            .Which.Should()
            .Match<ClientPublishTargetSnapshot>(x =>
                x.Protocol == PublishProtocol.Folder && x.RemotePath == _folder && x.PublicUrl == ""
            );
    }

    private SetupClientFile Source() =>
        new()
        {
            Repository = _git.Url,
            Branch = ClientGitHost.MAIN,
            Folder = _folder,
        };

    private async Task<string> ApplyAsync(SetupClientFile source)
    {
        using var output = new StringWriter();

        await SetupClient.ApplyAsync(
            _services,
            source,
            new SetupConsole(TextReader.Null, output),
            Ct
        );

        return output.ToString();
    }
}
