using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Gamedata.ClientReleases.Building;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.ClientReleases.Enums;
using Turbo.Primitives.ClientReleases.Snapshots;
using Turbo.Primitives.Settings.Snapshots;
using Xunit;

namespace Turbo.Tests.ClientReleases;

/// <summary>
/// Building the client from its repository (<c>docs/client-releases.md</c>), with the real git
/// over the web: what staff ask for, what a push does by itself, and whom the access token is given.
/// What a deploy does with the build is in <see cref="ClientReleaseTests"/>.
/// </summary>
public sealed class ClientRepositoryTests : IAsyncLifetime
{
    private readonly ClientGitHost _git = new();
    private readonly ClientReleaseHotel _hotel;

    public ClientRepositoryTests() => _hotel = new ClientReleaseHotel(_git);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _git.StartAsync(Ct);
        await _hotel.Protocol.ReloadAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _hotel.Service.StopAsync(CancellationToken.None);
        _hotel.Dispose();
        await _git.DisposeAsync();
    }

    [Fact]
    public async Task The_branch_is_built_and_goes_live_with_new_packet_ids()
    {
        NeedsShell();
        _hotel.Shuffles(true);
        var play = await _hotel.AddTargetAsync("play", Ct);
        var spoken = _hotel.Protocol.Revision;
        var commit = _git.Push("Rooms have doors");
        await _hotel.Service.SaveRepositoryAsync(_git.Edit(), Ct);

        await _hotel.Service.BuildAsync(null, ClientReleaseHotel.STAFF, Ct);
        var job = await _hotel.JobAsync(Ct);

        job.Error.Should().BeNull("the log says {0}", string.Join('\n', job.Log));
        _hotel.Protocol.Revision.Should().NotBe(spoken);
        ClientReleaseHotel.RevisionOf(play).Should().Be(_hotel.Protocol.Revision);
        ClientReleaseHotel
            .Read(play)
            .Should()
            .Contain($"assets/index-{ClientGitHost.BUILD}.js", "that is the client the branch has");
        (await _hotel.Service.GetLiveReleaseAsync(Ct))
            .Should()
            .Match<ClientReleaseSnapshot>(x =>
                x.Source == ClientReleaseSource.Repository
                && x.Branch == ClientGitHost.MAIN
                && x.CommitTitle == "Rooms have doors"
                && x.PlayerId == ClientReleaseHotel.STAFF.Value
            );
        _git.Wrote("environment.txt")
            .Split('\n')
            .Should()
            .Contain($"NITRO_BUILD={commit[..12]}", "a build is named by its commit");
    }

    [Fact]
    public async Task A_push_goes_live_by_itself_once_the_hotel_says_so()
    {
        NeedsShell();
        await _hotel.AddTargetAsync("play", Ct);
        await _hotel.Service.SaveRepositoryAsync(_git.Edit(), Ct);
        var spoken = _hotel.Protocol.Revision;

        _git.Push("Pushed while pushes wait for staff");
        (await _hotel.Service.DeployPushedAsync(Ct)).Should().BeNull();

        Configure(deployOnPush: true, shuffle: true);
        (await _hotel.Service.DeployPushedAsync(Ct))
            .Should()
            .BeNull("only what is pushed from now on is a push");

        var commit = _git.Push("Pushed after");
        (await _hotel.Service.DeployPushedAsync(Ct)).Should().NotBeNull();
        var job = await _hotel.JobAsync(Ct);

        job.Error.Should().BeNull();
        job.PlayerId.Should().Be(0, "no staff started it");
        _hotel.Protocol.Revision.Should().NotBe(spoken, "every release shuffles here");
        (await _hotel.Service.GetLiveReleaseAsync(Ct))!.CommitTitle.Should().Be("Pushed after");
        (await RepositoryAsync()).HeadCommit.Should().Be(commit);
        (await _hotel.Service.DeployPushedAsync(Ct)).Should().BeNull("it is live already");
    }

    /// <summary>The setup does, as another process (<c>Turbo.Main setup --client</c>).</summary>
    [Fact]
    public async Task A_build_that_is_asked_for_is_made_once_also_when_pushes_wait_for_staff()
    {
        NeedsShell();
        await _hotel.AddTargetAsync("play", Ct);
        await _hotel.Service.SaveRepositoryAsync(_git.Edit(), Ct);

        (await _hotel.Service.DeployPushedAsync(Ct)).Should().BeNull();
        await _hotel.Service.AskForBuildAsync(Ct);

        (await _hotel.Service.DeployPushedAsync(Ct)).Should().NotBeNull();
        (await _hotel.JobAsync(Ct)).Error.Should().BeNull();
        (await _hotel.Service.GetLiveReleaseAsync(Ct)).Should().NotBeNull();
        (await _hotel.Service.DeployPushedAsync(Ct)).Should().BeNull("it was made");
    }

    [Fact]
    public async Task A_chosen_commit_is_built_and_stays_live_when_others_are_pushed()
    {
        NeedsShell();
        var play = await _hotel.AddTargetAsync("play", Ct);
        var wanted = _git.Push("The good one", x => Rename(x, "good"));
        _git.Push("The bad one", x => Rename(x, "bad"));
        await _hotel.Service.SaveRepositoryAsync(_git.Edit(), Ct);
        Configure(deployOnPush: true);
        _hotel.Fakes.Handlers["SaveAsync"] = x =>
        {
            x.Args[0].Should().Be("Turbo:ClientUpdate:DeployOnPush");
            Configure(deployOnPush: bool.Parse((string)x.Args[1]!));

            return Task.FromResult<ServerSettingSnapshot>(null!);
        };

        var commits = await _hotel.Service.ListCommitsAsync(Ct);

        commits
            .Select(x => x.Title)
            .Should()
            .Equal("The bad one", "The good one", "The first client");
        commits[1].Hash.Should().Be(wanted);

        // As a release is named, which is how the panel asks for a commit.
        await _hotel.Service.BuildAsync(wanted[..12], ClientReleaseHotel.STAFF, Ct);
        var job = await _hotel.JobAsync(Ct);

        job.Error.Should().BeNull("the log says {0}", string.Join('\n', job.Log));
        job.Title.Should().Be($"Build and deploy {wanted[..12]}");
        job.Log.Should().Contain(x => x.StartsWith("Auto deploy was turned off"));
        ClientReleaseHotel.Read(play).Should().Contain("index-good.js");
        _hotel.Service.GetStatus().DeployOnPush.Should().BeFalse();
        _git.Push("Pushed after", x => Rename(x, "after"));
        (await _hotel.Service.DeployPushedAsync(Ct)).Should().BeNull();
        ClientReleaseHotel.Read(play).Should().Contain("index-good.js");

        static void Rename(string repository, string build)
        {
            Directory.Delete(Path.Combine(repository, "built"), recursive: true);

            foreach (var (path, content) in ClientReleaseHotel.Files(build))
            {
                var file = Path.Combine(repository, "built", path);

                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, content);
            }
        }
    }

    [Fact]
    public async Task A_chosen_commit_is_built_and_it_is_said_when_auto_deploy_can_not_be_turned_off()
    {
        NeedsShell();
        await _hotel.AddTargetAsync("play", Ct);
        await _hotel.Service.SaveRepositoryAsync(_git.Edit(), Ct);
        Configure(deployOnPush: true);
        _hotel.Fakes.Handlers["SaveAsync"] = _ =>
            throw new ArgumentException("The environment sets it.");

        await _hotel.Service.BuildAsync(_git.Head, ClientReleaseHotel.STAFF, Ct);
        var job = await _hotel.JobAsync(Ct);

        job.Error.Should().BeNull();
        job.Log.Should()
            .Contain(x => x.Contains("still on") && x.Contains("The environment sets it."));
    }

    /// <summary>GitHub gives out the commits of anybody's fork under the repository's own address.</summary>
    [Fact]
    public async Task Only_a_commit_of_the_branch_is_built()
    {
        NeedsShell();
        await _hotel.AddTargetAsync("play", Ct);
        _git.Branch("theirs");
        var theirs = _git.PushTo("theirs", "Not on the branch");
        await _hotel.Service.SaveRepositoryAsync(_git.Edit(), Ct);
        Configure(deployOnPush: true);

        (await Refused(() => Build(theirs))).Should().Contain($"no commit {theirs}");
        (await Refused(() => Build("main"))).Should().Contain("hash");
        (await Refused(() => Build(_git.Head[..6]))).Should().Contain("hash");
        (await Refused(() => Build("--output=x"))).Should().Contain("hash");

        _hotel.Service.GetStatus().Job.Should().BeNull();
        _hotel
            .Fakes.Log.Calls.Should()
            .NotContain(x => x.Method == "SaveAsync", "auto deploy is left as it was");

        Task Build(string commit) =>
            _hotel.Service.BuildAsync(commit, ClientReleaseHotel.STAFF, Ct);
    }

    [Fact]
    public async Task A_build_that_does_not_go_live_is_not_kept()
    {
        NeedsShell();
        await _hotel.AddTargetAsync("play", Ct);
        await _hotel.Service.SaveRepositoryAsync(_git.Edit(), Ct);
        _hotel.Web.Folders["play.test"] = "another-folder";

        await _hotel.Service.BuildAsync(null, ClientReleaseHotel.STAFF, Ct);

        (await _hotel.JobAsync(Ct)).Error.Should().Contain("404");
        (await _hotel.Service.GetLiveReleaseAsync(Ct)).Should().BeNull();
        _hotel.Stored.Should().BeEmpty();
    }

    [Fact]
    public async Task Stopped_while_players_are_warned_nothing_changes()
    {
        NeedsShell();
        var play = await _hotel.AddTargetAsync("play", Ct);
        await _hotel.DeployAsync("one", Ct);
        var page = ClientReleaseHotel.Read(play);
        var spoken = _hotel.Protocol.Revision;
        await _hotel.Service.SaveRepositoryAsync(_git.Edit(), Ct);
        _hotel.Config.Set(ClientReleaseHotel.ConfigOf(shuffle: true, notice: 600));

        await _hotel.Service.BuildAsync(null, ClientReleaseHotel.STAFF, Ct);
        await _hotel.JobAsync(x => x.Phase == "Warning players", Ct);
        _hotel.Service.CancelJob().Should().BeTrue();
        (await _hotel.JobAsync(Ct)).Status.Should().Be(ClientJobStatus.Canceled);

        ClientReleaseHotel.Read(play).Should().Be(page);
        _hotel.Protocol.Revision.Should().Be(spoken);
    }

    [Fact]
    public async Task The_server_looks_for_pushes_as_it_runs()
    {
        NeedsShell();
        await _hotel.AddTargetAsync("play", Ct);
        await _hotel.Service.SaveRepositoryAsync(_git.Edit(), Ct);
        Configure(deployOnPush: true);
        _git.Push("Found by itself");
        using var watcher = new ClientRepositoryWatcher(
            _hotel.Service,
            _hotel.Config,
            TimeProvider.System,
            NullLogger<ClientRepositoryWatcher>.Instance
        );

        await watcher.StartAsync(Ct);
        var job = await _hotel.JobAsync(Ct);
        await watcher.StopAsync(Ct);

        job.Error.Should().BeNull();
        (await _hotel.Service.GetLiveReleaseAsync(Ct))!.CommitTitle.Should().Be("Found by itself");
    }

    [Fact]
    public async Task A_push_that_does_not_build_changes_nothing_and_waits_for_the_next()
    {
        NeedsShell();
        var play = await _hotel.AddTargetAsync("play", Ct);
        await _hotel.Service.SaveRepositoryAsync(_git.Edit(), Ct);
        Configure(deployOnPush: true, shuffle: true);
        var spoken = _hotel.Protocol.Revision;

        _git.Push("Broken", x => File.WriteAllText(Path.Combine(x, "broken"), ""));
        await _hotel.Service.DeployPushedAsync(Ct);
        var job = await _hotel.JobAsync(Ct);

        job.Status.Should().Be(ClientJobStatus.Failed);
        job.Error.Should().Contain("did not build");
        job.Log.Should().Contain("client.tsx(1,1): that is no client");
        _hotel.Protocol.Revision.Should().Be(spoken);
        Directory.GetFiles(play).Should().BeEmpty();
        (await _hotel.Service.GetLiveReleaseAsync(Ct)).Should().BeNull();
        (await _hotel.Service.DeployPushedAsync(Ct))
            .Should()
            .BeNull("it would fail again every minute");

        _git.Push("Mended", x => File.Delete(Path.Combine(x, "broken")));
        await _hotel.Service.DeployPushedAsync(Ct);

        (await _hotel.JobAsync(Ct)).Error.Should().BeNull();
    }

    [Fact]
    public async Task A_build_the_server_stopped_over_is_made_when_it_is_back_and_one_staff_stopped_is_not()
    {
        NeedsShell();
        await _hotel.AddTargetAsync("play", Ct);
        await _hotel.Service.SaveRepositoryAsync(_git.Edit(), Ct);
        Configure(deployOnPush: true);
        _git.Push("Slow", x => File.WriteAllText(Path.Combine(x, "slow"), ""));

        await _hotel.Service.DeployPushedAsync(Ct);
        await BuildingAsync();
        await _hotel.RestartAsync(Ct);

        (await _hotel.Service.DeployPushedAsync(Ct)).Should().NotBeNull("nobody stopped it");
        await BuildingAsync();
        _hotel.Service.CancelJob().Should().BeTrue();

        (await _hotel.JobAsync(Ct)).Status.Should().Be(ClientJobStatus.Canceled);
        (await _hotel.Service.DeployPushedAsync(Ct)).Should().BeNull();

        Task<ClientJobSnapshot> BuildingAsync() =>
            _hotel.JobAsync(
                x => x.Phase == "Building the client" && _git.Wrote("environment.txt").Length > 0,
                Ct
            );
    }

    [Fact]
    public async Task A_private_repository_is_read_with_its_token_which_goes_nowhere_else()
    {
        NeedsShell();
        const string TOKEN = "ghp_a-secret-token";
        await _hotel.AddTargetAsync("play", Ct);
        _git.Token = TOKEN;

        (await Refused(() => _hotel.Service.ListBranchesAsync(_git.Edit(), Ct)))
            .Should()
            .Contain("private");
        (await Refused(() => _hotel.Service.SaveRepositoryAsync(_git.Edit(token: "wrong"), Ct)))
            .Should()
            .Contain("does not open");

        await _hotel.Service.SaveRepositoryAsync(_git.Edit(token: TOKEN), Ct);
        // Saved again without it, the one saved is kept.
        await _hotel.Service.SaveRepositoryAsync(_git.Edit(), Ct);
        await _hotel.Service.BuildAsync(null, ClientReleaseHotel.STAFF, Ct);
        var job = await _hotel.JobAsync(Ct);

        job.Error.Should().BeNull();
        (await RepositoryAsync()).HasToken.Should().BeTrue();

        await using (var db = await _hotel.Db.CreateDbContextAsync(Ct))
            System
                .Text.Encoding.UTF8.GetString((await db.ClientRepositories.SingleAsync(Ct)).Token!)
                .Should()
                .NotContain(TOKEN);

        _git.Wrote("environment.txt")
            .Should()
            .NotContain("GIT_CONFIG", "the build has no use for it");
        Directory
            .EnumerateFiles(
                Path.Combine(_hotel.ReleaseFolder, "source", ".git"),
                "*",
                SearchOption.AllDirectories
            )
            .Select(File.ReadAllText)
            .Should()
            .NotContain(x => x.Contains(TOKEN));

        // The same host by another name is another host: it is not sent the token saved for this one.
        (
            await Refused(() =>
                _hotel.Service.ListBranchesAsync(
                    _git.Edit() with
                    {
                        Url = _git.Url.Replace("127.0.0.1", "localhost"),
                    },
                    Ct
                )
            )
        )
            .Should()
            .Contain("private");
    }

    [Fact]
    public async Task Staff_choose_from_the_branches_there_are()
    {
        _git.Branch("beta");

        var found = await _hotel.Service.ListBranchesAsync(_git.Edit(""), Ct);

        found.Branches.Should().Equal("beta", ClientGitHost.MAIN);
        found.Default.Should().Be(ClientGitHost.MAIN);
        (await Refused(() => _hotel.Service.SaveRepositoryAsync(_git.Edit("gone"), Ct)))
            .Should()
            .Contain("no branch gone");
        (await _hotel.Service.GetRepositoryAsync(Ct)).Should().BeNull();
    }

    [Fact]
    public async Task A_branch_that_goes_is_said_and_builds_nothing()
    {
        _git.Branch("beta");
        await _hotel.Service.SaveRepositoryAsync(_git.Edit("beta"), Ct);
        await _hotel.Service.SaveRepositoryAsync(_git.Edit(), Ct);
        (await RepositoryAsync()).Error.Should().BeNull();

        _git.Token = "private from now on";

        (await _hotel.Service.DeployPushedAsync(Ct)).Should().BeNull();
        (await RepositoryAsync()).Error.Should().Contain("private");
    }

    [Theory]
    [InlineData("")]
    [InlineData("nitrodevco/nitro-next")]
    [InlineData("git@github.com:nitrodevco/nitro-next.git")]
    [InlineData("ssh://git@github.com/nitrodevco/nitro-next.git")]
    [InlineData("file:///srv/turbo")]
    [InlineData("/srv/turbo")]
    [InlineData("ext::sh -c whoami")]
    [InlineData("--upload-pack=whoami")]
    [InlineData("https://github.com")]
    [InlineData("https://someone:secret@github.com/nitrodevco/nitro-next.git")]
    public async Task Only_a_repositorys_web_address_is_taken(string url)
    {
        var save = () => _hotel.Service.SaveRepositoryAsync(_git.Edit() with { Url = url }, Ct);

        await save.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task What_a_build_needs_is_asked_for_before_it_starts()
    {
        (await Refused(Build)).Should().Contain("no repository");

        await _hotel.Service.SaveRepositoryAsync(_git.Edit(), Ct);

        (await Refused(Build)).Should().Contain("Add a target");
        _hotel.Service.GetStatus().BuildProblem.Should().BeNull();

        using var bare = new ClientReleaseHotel();

        bare.Service.GetStatus().BuildProblem.Should().ContainAll("git", "Node.js", "corepack");

        (await _hotel.Service.ForgetRepositoryAsync(Ct)).Should().BeTrue();
        (await _hotel.Service.GetRepositoryAsync(Ct)).Should().BeNull();

        Task Build() => _hotel.Service.BuildAsync(null, ClientReleaseHotel.STAFF, Ct);
    }

    /// <summary>The server's environment holds the database's password, and a build runs others' code.</summary>
    [Fact]
    public async Task A_build_is_not_given_the_servers_own_environment()
    {
        NeedsShell();
        const string SECRET = "TURBO_TESTS_CLIENT_BUILD_SECRET";
        Environment.SetEnvironmentVariable(SECRET, "hotel");

        try
        {
            var names = new List<string>();

            await BuildCommands
                .OfThisServer()
                .RunAsync(
                    "env",
                    [],
                    Path.GetTempPath(),
                    new Dictionary<string, string> { ["NITRO_BUILD"] = "one" },
                    (line, _) => names.Add(line.Split('=')[0]),
                    Ct
                );

            names.Should().Contain("PATH").And.Contain("NITRO_BUILD").And.NotContain(SECRET);
        }
        finally
        {
            Environment.SetEnvironmentVariable(SECRET, null);
        }
    }

    private static void NeedsShell() =>
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a shell script stands in for corepack");

    private void Configure(bool deployOnPush, bool shuffle = false) =>
        _hotel.Config.Set(
            new ClientUpdateConfig
            {
                ReloadNoticeSeconds = 0,
                PageCheckSeconds = 0,
                DeployOnPush = deployOnPush,
                ShuffleOnRelease = shuffle,
                RepositoryCheckSeconds = 1,
            }
        );

    private async Task<ClientRepositorySnapshot> RepositoryAsync() =>
        (await _hotel.Service.GetRepositoryAsync(Ct))!;

    /// <summary>What staff are told.</summary>
    private static async Task<string> Refused(Func<Task> action) =>
        (await action.Should().ThrowAsync<Exception>()).Which is { } refusal
        && refusal is ArgumentException or InvalidOperationException
            ? refusal.Message
            : throw new InvalidOperationException("It was not refused in words.");
}
