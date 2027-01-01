using FluentAssertions;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.ClientReleases.Enums;
using Turbo.Primitives.ClientReleases.Snapshots;
using Xunit;

namespace Turbo.Tests.ClientReleases;

/// <summary>
/// The imager that is built with the client and handed to the service that runs it
/// (<see cref="ImagerServiceStub"/>): what it is given, and what the hotel says of it.
/// </summary>
public sealed class ClientImagerTests : IAsyncLifetime
{
    private readonly ClientGitHost _git = new();
    private readonly ClientReleaseHotel _hotel;
    private readonly ImagerServiceStub _service;

    public ClientImagerTests()
    {
        _hotel = new ClientReleaseHotel(_git);
        _service = new ImagerServiceStub(_hotel.ReleaseFolder);
        Turn(on: true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a shell script stands in for corepack");
        await _git.StartAsync(Ct);
        await _hotel.Protocol.ReloadAsync(Ct);
        await _hotel.Service.SaveRepositoryAsync(_git.Edit(), Ct);
        await _hotel.Service.StartAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _hotel.Service.StopAsync(CancellationToken.None);
        await _service.DisposeAsync();
        _hotel.Dispose();
        await _git.DisposeAsync();
    }

    [Fact]
    public async Task The_imager_of_the_same_commit_runs_once_the_client_is_live()
    {
        var play = await _hotel.AddTargetAsync("play", Ct);
        var commit = _git.Push("Draws hats", x => ClientGitHost.AddImager(x))[..12];
        _service.Start();

        var job = await BuildAsync();

        job.Error.Should().BeNull("the log says {0}", string.Join('\n', job.Log));
        job.Result.Should().EndWith($"The imager of {commit} draws now.");
        File.Exists(Path.Combine(play, "index.html")).Should().BeTrue();
        _git.Wrote("corepack.txt")
            .Should()
            .Contain("workspaces focus @nitrodevco/nitro-react @nitrodevco/nitro-imager");

        // It runs from there while the repository is at another commit.
        var build = Path.Combine(_service.Folder, _service.Kept.Should().ContainSingle().Which);

        foreach (
            var file in new[]
            {
                "dist/main.js",
                "dist/node_modules/@napi-rs/canvas/index.js",
                "data/badge-parts.json",
                "package.json",
            }
        )
            File.Exists(Path.Combine(build, file)).Should().BeTrue(file);

        (await File.ReadAllTextAsync(Path.Combine(build, "nitro-config.json"), Ct))
            .Should()
            .Contain("the client", "the service reads from it where the client's files are");
        _service
            .Wanted!.Value.GetProperty("hotel")
            .GetString()
            .Should()
            .Be(
                "http://127.0.0.1:8090",
                "the hotel listens on every address, and this one is here"
            );

        var status = await _hotel.Service.GetImagerAsync(Ct);

        status.Status.Should().Be(ClientImagerStatus.Running);
        status.Running.Should().Be(commit);
        status.Wanted.Should().Be(commit);
        status.Problem.Should().BeNull();
        status.ListensAt.Should().Be("127.0.0.1:3030");
    }

    [Fact]
    public async Task One_that_does_not_start_leaves_the_client_live_and_the_one_before_running()
    {
        await _hotel.AddTargetAsync("play", Ct);
        var first = _git.Push("Draws hats", x => ClientGitHost.AddImager(x))[..12];
        _service.Start();
        await BuildAsync();

        var second = _git.Push("Draws nothing")[..12];
        _service.Fails = "It has no figures.";
        var job = await BuildAsync();

        job.Status.Should().Be(ClientJobStatus.Done);
        job.Result.Should()
            .Contain($"the one of {first} goes on")
            .And.Contain("It has no figures.");
        (await _hotel.Service.GetLiveReleaseAsync(Ct))!.CommitTitle.Should().Be("Draws nothing");

        var status = await _hotel.Service.GetImagerAsync(Ct);

        status.Running.Should().Be(first);
        status.Wanted.Should().Be(second);
        status.Problem.Should().Be("It has no figures.");
        _service.Kept.Should().HaveCount(2, "one runs, and the other can be tried again");

        // The next one runs, and nothing needs the two before it.
        _service.Fails = null;
        var third = _git.Push("Draws shoes")[..12];
        await BuildAsync();

        _service.Kept.Should().ContainSingle().Which.Should().StartWith(third);
    }

    [Fact]
    public async Task Without_its_service_the_client_goes_live_and_the_imager_waits()
    {
        await _hotel.AddTargetAsync("play", Ct);
        _git.Push("Draws hats", x => ClientGitHost.AddImager(x));

        (await _hotel.Service.GetImagerAsync(Ct)).Status.Should().Be(ClientImagerStatus.Absent);

        var job = await BuildAsync();

        job.Status.Should().Be(ClientJobStatus.Done);
        job.Result.Should().Contain("service does not run on this server");
        _service.Wanted.Should().NotBeNull("it is there for the service once that is started");

        await _hotel
            .Service.Invoking(x => x.RestartImagerAsync(Ct))
            .Should()
            .ThrowAsync<InvalidOperationException>();

        // One that was stopped hard says no more, and its last word is not taken for now.
        _service.Say(null, ago: TimeSpan.FromMinutes(1));
        (await _hotel.Service.GetImagerAsync(Ct)).Status.Should().Be(ClientImagerStatus.Absent);

        _service.Say(null);
        (await _hotel.Service.GetImagerAsync(Ct)).Status.Should().Be(ClientImagerStatus.Starting);
    }

    [Fact]
    public async Task Staff_have_the_same_build_started_anew()
    {
        await _hotel.AddTargetAsync("play", Ct);
        _git.Push("Draws hats", x => ClientGitHost.AddImager(x));
        _service.Start();

        (await _hotel.Service.GetImagerAsync(Ct)).Status.Should().Be(ClientImagerStatus.Waiting);
        await _hotel
            .Service.Invoking(x => x.RestartImagerAsync(Ct))
            .Should()
            .ThrowAsync<InvalidOperationException>("none was built");
        await BuildAsync();
        var before = _service.Wanted!.Value;

        await _hotel.Service.RestartImagerAsync(Ct);

        var after = _service.Wanted!.Value;

        after
            .GetProperty("request")
            .GetString()
            .Should()
            .NotBe(before.GetProperty("request").GetString());
        after.GetProperty("build").GetString().Should().Be(before.GetProperty("build").GetString());
    }

    [Fact]
    public async Task An_imager_that_does_not_build_leaves_everything_as_it_was()
    {
        await _hotel.AddTargetAsync("play", Ct);
        _git.Push("Draws hats", x => ClientGitHost.AddImager(x));
        _service.Start();
        await BuildAsync();
        var kept = _service.Kept;

        _git.Push("Broken", x => File.WriteAllText(Path.Combine(x, "broken-imager"), ""));
        var job = await BuildAsync();

        job.Error.Should().Contain("The imager did not build");
        string.Join('\n', job.Log).Should().Contain("that is no imager");
        (await _hotel.Service.GetLiveReleaseAsync(Ct))!.CommitTitle.Should().Be("Draws hats");
        _service.Kept.Should().Equal(kept);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_commit_from_before_goes_live_without_one(bool hasOldImager)
    {
        await _hotel.AddTargetAsync("play", Ct);
        _git.Push("An old one", x =>
        {
            if (hasOldImager)
                ClientGitHost.AddImager(x, alone: false);
        });
        _service.Start();

        var job = await BuildAsync();

        job.Error.Should().BeNull();
        string.Join('\n', job.Log).Should().Contain("has none to run");
        _service.Wanted.Should().BeNull();
    }

    [Fact]
    public async Task A_hotel_that_has_it_off_builds_the_client_alone()
    {
        Turn(on: false);
        await _hotel.AddTargetAsync("play", Ct);
        _git.Push("Draws hats", x => ClientGitHost.AddImager(x));

        (await BuildAsync()).Error.Should().BeNull();

        _git.Wrote("corepack.txt").Should().NotContain("nitro-imager");
        _service.Wanted.Should().BeNull();
        (await _hotel.Service.GetImagerAsync(Ct)).Status.Should().Be(ClientImagerStatus.Off);
    }

    [Fact]
    public async Task Turned_off_it_stops_and_turned_on_the_same_build_runs_again()
    {
        await _hotel.AddTargetAsync("play", Ct);
        var commit = _git.Push("Draws hats", x => ClientGitHost.AddImager(x))[..12];
        _service.Start();
        var built = await BuildAsync();

        Turn(on: false);

        (await _hotel.Service.GetImagerAsync(Ct)).Status.Should().Be(ClientImagerStatus.Off);
        _service.Wanted!.Value.GetProperty("run").GetBoolean().Should().BeFalse();
        _service.Kept.Should().ContainSingle("it is there for when it is turned on");
        await _hotel
            .Service.Invoking(x => x.RestartImagerAsync(Ct))
            .Should()
            .ThrowAsync<InvalidOperationException>("it is off");

        Turn(on: true);

        (await ImagerAsync(ClientImagerStatus.Running)).Running.Should().Be(commit);
        _hotel.Service.GetStatus().Job!.Id.Should().Be(built.Id, "nothing had to be built");
    }

    [Fact]
    public async Task Turned_on_it_is_built_of_the_live_client_which_stays_as_it_is()
    {
        Turn(on: false);
        await _hotel.AddTargetAsync("play", Ct);
        var live = _git.Push("Draws hats", x => ClientGitHost.AddImager(x))[..12];
        _service.Start();
        await BuildAsync();
        var published = (await _hotel.Service.GetLiveReleaseAsync(Ct))!;
        _git.Push("Not deployed yet");

        Turn(on: true);

        // Whoever turned it on sees at once that it is being built.
        (await _hotel.Service.GetImagerAsync(Ct)).Status.Should().Be(ClientImagerStatus.Waiting);
        _hotel.Service.GetStatus().Job!.Title.Should().Be($"Build the imager of {live}");

        var job = await _hotel.JobAsync(Ct);

        job.Error.Should().BeNull("the log says {0}", string.Join('\n', job.Log));
        job.Result.Should().Be($"The imager of {live} draws now.");
        (await ImagerAsync(ClientImagerStatus.Running)).Running.Should().Be(live);
        (await _hotel.Service.GetLiveReleaseAsync(Ct)).Should().BeEquivalentTo(published);
    }

    /// <summary>The build began without it, or with it, and staff changed their mind before it was live.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task What_was_turned_while_the_client_was_built_counts(bool on)
    {
        Turn(!on);
        await _hotel.AddTargetAsync("play", Ct);
        var commit = _git.Push("Draws hats", x => ClientGitHost.AddImager(x))[..12];
        _service.Start();
        _hotel.Web.Asked = _ => Turn(on);

        var job = await BuildAsync();

        job.Error.Should().BeNull();
        job.Result.Should()
            .EndWith(on ? $"The imager of {commit} draws now." : "The imager is off.");

        var status = await _hotel.Service.GetImagerAsync(Ct);

        status.Status.Should().Be(on ? ClientImagerStatus.Running : ClientImagerStatus.Off);
        status.Running.Should().Be(on ? commit : null);
    }

    [Fact]
    public async Task Turned_off_while_the_server_was_down_it_stops_as_that_starts()
    {
        await _hotel.AddTargetAsync("play", Ct);
        _git.Push("Draws hats", x => ClientGitHost.AddImager(x));
        _service.Start();
        await BuildAsync();

        await _hotel.Service.StopAsync(Ct);
        _hotel.Service.Dispose();
        Turn(on: false);
        _service.Wanted!.Value.GetProperty("run").GetBoolean().Should().BeTrue();
        await _hotel.RestartAsync(Ct);
        await _hotel.Service.StartAsync(Ct);

        await UntilAsync(() => !_service.Wanted!.Value.GetProperty("run").GetBoolean());
    }

    /// <summary>The setup turns it on from another process, and asks for the build right after.</summary>
    [Fact]
    public async Task What_the_setup_has_just_turned_on_is_in_the_build_it_asks_for()
    {
        Turn(on: false);
        _hotel.Fakes.Handlers["CheckAsync"] = _ =>
        {
            Turn(on: true);

            return Task.FromResult(true);
        };
        await _hotel.AddTargetAsync("play", Ct);
        _git.Push("Draws hats", x => ClientGitHost.AddImager(x));
        await _hotel.Service.AskForBuildAsync(Ct);

        (await _hotel.Service.DeployPushedAsync(Ct)).Should().NotBeNull();
        (await _hotel.JobAsync(Ct)).Error.Should().BeNull();

        _service.Wanted.Should().NotBeNull();
    }

    private void Turn(bool on) =>
        _hotel.Config.Change(
            new ClientUpdateConfig
            {
                RunImager = on,
                ShuffleOnRelease = false,
                ReloadNoticeSeconds = 0,
                PageCheckSeconds = 0,
            }
        );

    private async Task<ClientImagerSnapshot> ImagerAsync(ClientImagerStatus reached)
    {
        ClientImagerSnapshot? now = null;

        await UntilAsync(async () =>
            (now = await _hotel.Service.GetImagerAsync(Ct)).Status == reached
        );

        return now!;
    }

    private static Task UntilAsync(Func<bool> reached) =>
        UntilAsync(() => Task.FromResult(reached()));

    private static async Task UntilAsync(Func<Task<bool>> reached)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));

        while (!await reached())
            await Task.Delay(5, timeout.Token);
    }

    private async Task<ClientJobSnapshot> BuildAsync()
    {
        await _hotel.Service.BuildAsync(null, ClientReleaseHotel.STAFF, Ct);

        return await _hotel.JobAsync(Ct);
    }
}
