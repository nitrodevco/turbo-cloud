using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Turbo.Crypto.Configuration;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.ClientReleases.Enums;
using Turbo.Primitives.Networking.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.ClientReleases;

/// <summary>
/// Publishing the hotel's client (<c>docs/client-releases.md</c>): one build made the hotel's own
/// without building it again, at every target or at none, with the packet ids and the key changing
/// at the moment the page does.
/// </summary>
public sealed class ClientReleaseTests : IAsyncLifetime
{
    private readonly ClientReleaseHotel _hotel = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _hotel.Protocol.ReloadAsync(Ct);

    public ValueTask DisposeAsync()
    {
        _hotel.Dispose();

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_deploy_makes_a_build_the_hotels_own_and_disconnects_nobody()
    {
        var play = await _hotel.AddTargetAsync("play", Ct);
        var release = await _hotel.AddReleaseAsync("one", Ct);

        var job = await _hotel.DeployAsync(release.Id, shuffle: false, Ct);

        job.Error.Should().BeNull();
        job.Status.Should().Be(ClientJobStatus.Done);

        var packets = ClientReleaseHotel.PacketsOf(play);

        packets.GetProperty("revision").GetString().Should().Be(_hotel.Protocol.Revision);
        packets
            .GetProperty("incoming")
            .GetProperty("PingMessage")
            .GetInt32()
            .Should()
            .Be(_hotel.Protocol.Manifest.Incoming["PingMessage"]);
        ClientReleaseHotel
            .Read(play, ClientReleaseHotel.HotelFileOf(play))
            .Should()
            .Contain(
                """{"nitro.config.url":["/config/nitro-config.json","https://hotel.test/gamedata/external_variables/0"]}"""
            );
        FilesIn(play)
            .Should()
            .BeEquivalentTo(
                "index.html",
                ClientReleaseHotel.HotelFileOf(play),
                "assets/index-one.js",
                "assets/vendor-1.js",
                "config/nitro-config.json"
            );
        (await _hotel.Service.ListReleasesAsync(Ct))
            .Should()
            .ContainSingle()
            .Which.Should()
            .Match<Turbo.Primitives.ClientReleases.Snapshots.ClientReleaseSnapshot>(x =>
                x.Live && x.Revision == _hotel.Protocol.Revision && !x.Encrypted
            );
        _hotel.SessionCalls.Should().BeEmpty("the ids are the ones everyone's client has");
    }

    [Fact]
    public async Task A_deploy_says_when_the_hotel_has_no_address_for_its_configuration()
    {
        await _hotel.AddTargetAsync("play", Ct);
        var release = await _hotel.AddReleaseAsync("one", Ct);

        (await _hotel.DeployAsync(release.Id, shuffle: false, Ct))
            .Log.Should()
            .NotContain(x => x.Contains("PublicUrl"));

        _hotel.Fakes.Handlers["get_PublicUrl"] = _ => "";

        (await _hotel.DeployAsync(release.Id, shuffle: false, Ct))
            .Log.Should()
            .ContainSingle(x => x.Contains("Turbo:Gamedata:PublicUrl is empty"));
    }

    [Fact]
    public async Task A_release_arrived_when_the_servers_clock_says_whatever_the_databases_does()
    {
        var clock = new ManualTimeProvider(ManualTimeProvider.FixedStart);
        using var hotel = new ClientReleaseHotel { Clock = clock };
        await hotel.RestartAsync(Ct);

        await hotel.AddReleaseAsync("one", Ct);

        (await hotel.Service.ListReleasesAsync(Ct))
            .Should()
            .ContainSingle()
            .Which.CreatedAt.Should()
            .Be(clock.GetUtcNow().UtcDateTime);
    }

    [Fact]
    public async Task A_deploy_that_shuffles_changes_the_ids_and_the_key_with_the_page()
    {
        _hotel.Crypto.Set(new CryptoConfig { Enabled = true });
        var play = await _hotel.AddTargetAsync("play", Ct);
        var release = await _hotel.AddReleaseAsync("one", Ct);
        await _hotel.DeployAsync(release.Id, shuffle: false, Ct);
        var before = ClientReleaseHotel.PacketsOf(play);

        // The same build again: nothing is built for the new ids.
        var job = await _hotel.DeployAsync(release.Id, shuffle: true, Ct);
        var after = ClientReleaseHotel.PacketsOf(play);

        job.Error.Should().BeNull();
        after
            .GetProperty("revision")
            .GetString()
            .Should()
            .Be(_hotel.Protocol.Revision)
            .And.NotBe(before.GetProperty("revision").GetString());
        after
            .GetProperty("encryption")
            .GetProperty("modulus")
            .GetString()
            .Should()
            .Be(new Turbo.Crypto.RsaService(_hotel.Protocol).PublicKey!.Modulus)
            .And.NotBe(before.GetProperty("encryption").GetProperty("modulus").GetString());
        _hotel.Manifests.Slots.Should().NotContainKey(PacketManifestSlot.Pending);
        _hotel.SessionCalls.Should().Equal("SendComposerAsync", "CloseSessionAsync");
    }

    [Fact]
    public async Task When_one_target_fails_every_target_and_the_ids_stay_as_they_were()
    {
        var first = await _hotel.AddTargetAsync("a", Ct);
        var second = await _hotel.AddTargetAsync("b", Ct);
        var one = await _hotel.AddReleaseAsync("one", Ct);
        await _hotel.DeployAsync(one.Id, shuffle: false, Ct);
        var two = await _hotel.AddReleaseAsync("two", Ct);
        var page = ClientReleaseHotel.Read(first);
        var spoken = _hotel.Protocol.Revision;

        // The second one's cache does not let go of its page, which only a look at it can tell.
        _hotel.Web.Cached["b.test"] = page;
        var job = await _hotel.DeployAsync(two.Id, shuffle: true, Ct);

        job.Status.Should().Be(ClientJobStatus.Failed);
        job.Error.Should()
            .Contain("https://b.test/")
            .And.Contain("Nothing was changed for players");

        foreach (var folder in new[] { first, second })
        {
            ClientReleaseHotel.Read(folder).Should().Be(page);
            ClientReleaseHotel.Read(folder, "config/nitro-config.json").Should().Contain("one");
        }

        _hotel.Protocol.Revision.Should().Be(spoken);
        _hotel.Manifests.Slots.Should().ContainKey(PacketManifestSlot.Pending);
        _hotel.SessionCalls.Should().BeEmpty();
        (await _hotel.Service.ListReleasesAsync(Ct)).Single(x => x.Live).Id.Should().Be(one.Id);

        // The ids still wait, so the next deploy takes them without drawing others.
        var waiting = _hotel.Manifests.Slots[PacketManifestSlot.Pending].Revision;
        _hotel.Web.Cached.Clear();
        (await _hotel.DeployAsync(two.Id, shuffle: false, Ct)).Error.Should().BeNull();

        _hotel.Protocol.Revision.Should().Be(waiting);
        ClientReleaseHotel.RevisionOf(second).Should().Be(waiting);
    }

    [Fact]
    public async Task New_files_that_players_cannot_load_stop_a_deploy_before_anything_is_replaced()
    {
        var play = await _hotel.AddTargetAsync("play", Ct);
        var release = await _hotel.AddReleaseAsync("one", Ct);
        _hotel.Web.Folders["play.test"] = "another-folder";

        var job = await _hotel.DeployAsync(release.Id, shuffle: false, Ct);

        job.Error.Should().Contain("https://play.test/assets/hotel-").And.Contain("404");
        FilesIn(play).Should().NotContain("index.html");
    }

    [Fact]
    public async Task Only_the_live_release_keeps_its_files_and_one_before_it_stays_listed()
    {
        await _hotel.AddTargetAsync("play", Ct);
        var one = await _hotel.AddReleaseAsync("one", Ct);
        await _hotel.DeployAsync(one.Id, shuffle: false, Ct);
        var two = await _hotel.AddReleaseAsync("two", Ct);

        _hotel.Stored.Should().Equal(one.Id, two.Id);
        (await _hotel.DeployAsync(two.Id, shuffle: true, Ct)).Error.Should().BeNull();

        _hotel.Stored.Should().Equal(two.Id);
        (await _hotel.Service.ListReleasesAsync(Ct))
            .Should()
            .SatisfyRespectively(
                x => (x.Id, x.Live, x.Problem).Should().Be((two.Id, true, (string?)null)),
                x => (x.Id, x.Live, x.Problem).Should().Be((one.Id, false, (string?)null))
            );
        (
            await _hotel
                .Service.Invoking(x => x.DeployAsync(one.Id, false, ClientReleaseHotel.STAFF, Ct))
                .Should()
                .ThrowAsync<InvalidOperationException>()
        ).WithMessage("*Build that one from its commit*");

        foreach (var published in new[] { one, two })
            await _hotel
                .Service.Invoking(x => x.DeleteReleaseAsync(published.Id, Ct))
                .Should()
                .ThrowAsync<InvalidOperationException>("the list is what was published");
    }

    [Fact]
    public async Task A_client_with_a_packet_this_server_lacks_is_kept_and_not_deployed()
    {
        await _hotel.AddTargetAsync("play", Ct);

        var release = await _hotel.AddReleaseAsync(
            ClientReleaseHotel.Zip(ClientReleaseHotel.Files("newer", "PacketOfTomorrowMessage")),
            Ct
        );

        release.Problem.Should().Contain("PacketOfTomorrowMessage");
        (
            await _hotel
                .Service.Invoking(x =>
                    x.DeployAsync(release.Id, true, ClientReleaseHotel.STAFF, Ct)
                )
                .Should()
                .ThrowAsync<InvalidOperationException>()
        ).WithMessage("*PacketOfTomorrowMessage*");
        _hotel.Manifests.Slots.Should().NotContainKey(PacketManifestSlot.Pending);
    }

    public static TheoryData<string, string, string?, string> Unusable =>
        new()
        {
            { "no record", "client.json", null, "no client.json" },
            { "no page", "index.html", null, "no index.html" },
            { "a page without the hotel's file", "index.html", "<html></html>", "doesn't load" },
            { "a newer format", "client.json", """{"format":2}""", "newer server" },
            { "no build's record", "client.json", """{"format":1}""", "client's build writes" },
            { "a path outside", "../outside.js", "x", "can't be a file" },
            { "a rooted path", "/etc/outside.js", "x", "can't be a file" },
            { "a drive", "C:/outside.js", "x", "can't be a file" },
        };

    [Theory]
    [MemberData(nameof(Unusable))]
    public async Task A_zip_that_is_no_client_is_refused_as_it_arrives(
        string what,
        string path,
        string? content,
        string why
    )
    {
        var files = ClientReleaseHotel.Files("one");

        if (content is null)
            files.Remove(path);
        else
            files[path] = content;

        (
            await _hotel
                .Invoking(x => x.AddReleaseAsync(ClientReleaseHotel.Zip(files), Ct))
                .Should()
                .ThrowAsync<ArgumentException>(what)
        ).WithMessage($"*{why}*");
        (await _hotel.Service.ListReleasesAsync(Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_zip_of_the_dist_folder_itself_made_on_windows_is_a_client_too()
    {
        var play = await _hotel.AddTargetAsync("play", Ct);
        var release = await _hotel.AddReleaseAsync(
            ClientReleaseHotel.Zip(
                ClientReleaseHotel
                    .Files("one")
                    .Select(x => KeyValuePair.Create($"dist\\{x.Key.Replace('/', '\\')}", x.Value))
            ),
            Ct
        );

        (await _hotel.DeployAsync(release.Id, shuffle: false, Ct)).Error.Should().BeNull();

        FilesIn(play).Should().Contain("assets/index-one.js");
    }

    [Fact]
    public async Task Files_no_client_uses_go_after_a_while_and_only_the_hotels_own()
    {
        var play = await _hotel.AddTargetAsync("play", Ct);
        await File.WriteAllTextAsync(Path.Combine(play, "robots.txt"), "staff's own", Ct);
        var one = await _hotel.AddReleaseAsync("one", Ct);
        await _hotel.DeployAsync(one.Id, shuffle: false, Ct);
        var two = await _hotel.AddReleaseAsync("two", Ct);
        await _hotel.DeployAsync(two.Id, shuffle: false, Ct);

        // A page opened before still loads parts of its own build.
        FilesIn(play).Should().Contain("assets/index-one.js");

        await using (var db = await _hotel.Db.CreateDbContextAsync(Ct))
            await db
                .ClientPublishedFiles.Where(x => x.UnusedSince != null)
                .ExecuteUpdateAsync(
                    x => x.SetProperty(f => f.UnusedSince, DateTime.UtcNow.AddDays(-8)),
                    Ct
                );

        await _hotel.DeployAsync(two.Id, shuffle: false, Ct);

        FilesIn(play)
            .Should()
            .NotContain("assets/index-one.js")
            .And.Contain(["assets/index-two.js", "assets/vendor-1.js", "robots.txt"]);
    }

    [Fact]
    public async Task Stopped_while_players_are_warned_nothing_changes()
    {
        var play = await _hotel.AddTargetAsync("play", Ct);
        var release = await _hotel.AddReleaseAsync("one", Ct);
        await _hotel.DeployAsync(release.Id, shuffle: false, Ct);
        var page = ClientReleaseHotel.Read(play);
        var spoken = _hotel.Protocol.Revision;
        _hotel.Config.Set(new ClientUpdateConfig { ReloadNoticeSeconds = 600 });

        await _hotel.Service.DeployAsync(release.Id, true, ClientReleaseHotel.STAFF, Ct);
        await _hotel.JobAsync(x => x.Phase == "Warning players", Ct);

        // The ids a countdown runs to do not change under it.
        await _hotel
            .Service.Invoking(x => x.ShuffleAsync(Ct))
            .Should()
            .ThrowAsync<InvalidOperationException>();
        (await _hotel.Service.GetStatusAsync(Ct)).ActivatesAtUtc.Should().NotBeNull();

        _hotel.Service.CancelJob().Should().BeTrue();
        (await _hotel.JobAsync(Ct)).Status.Should().Be(ClientJobStatus.Canceled);

        ClientReleaseHotel.Read(play).Should().Be(page);
        _hotel.Protocol.Revision.Should().Be(spoken);
        (await _hotel.Service.GetStatusAsync(Ct)).ActivatesAtUtc.Should().BeNull();
        (await _hotel.Service.DiscardPendingAsync(Ct)).Should().BeTrue();
    }

    [Fact]
    public async Task A_server_whose_packets_changed_publishes_the_live_client_again_as_it_starts()
    {
        var play = await _hotel.AddTargetAsync("play", Ct);
        var release = await _hotel.AddReleaseAsync("one", Ct);
        await _hotel.DeployAsync(release.Id, shuffle: true, Ct);

        (await _hotel.Service.RepublishStaleAsync(Ct)).Should().BeNull("the client has its ids");

        // An update brought a packet the stored ids have no number for: with one drawn they are
        // other ids than the client's, and named so.
        var stored = _hotel.Manifests.Slots[PacketManifestSlot.Current];
        _hotel.Manifests.Slots[PacketManifestSlot.Current] = stored with
        {
            Incoming = stored
                .Incoming.Where(x => x.Key != "PingMessage")
                .ToDictionary(x => x.Key, x => x.Value),
        };
        await _hotel.RestartAsync(Ct);
        await _hotel.Service.ShuffleAsync(Ct);
        var waiting = _hotel.Manifests.Slots[PacketManifestSlot.Pending].Revision;

        _hotel.Protocol.Revision.Should().NotBe(stored.Revision);
        ClientReleaseHotel.RevisionOf(play).Should().Be(stored.Revision);

        (await _hotel.Service.RepublishStaleAsync(Ct)).Should().NotBeNull();
        (await _hotel.JobAsync(Ct)).Error.Should().BeNull();

        ClientReleaseHotel.RevisionOf(play).Should().Be(_hotel.Protocol.Revision);
        _hotel
            .Manifests.Slots[PacketManifestSlot.Pending]
            .Revision.Should()
            .Be(waiting, "shuffled ids go on waiting for staff");
    }

    [Fact]
    public async Task A_shuffle_waits_for_the_client_that_is_built_elsewhere()
    {
        var play = await _hotel.AddTargetAsync("play", Ct);
        var release = await _hotel.AddReleaseAsync("one", Ct);
        await _hotel.DeployAsync(release.Id, shuffle: false, Ct);
        var spoken = _hotel.Protocol.Revision;
        _hotel.Config.Set(
            new ClientUpdateConfig
            {
                DeployUrl = ClientReleaseHotel.HOOK,
                ReloadNoticeSeconds = 0,
                PageCheckSeconds = 0,
            }
        );

        await _hotel.DeployAsync(release.Id, shuffle: false, Ct);
        _hotel.Web.HookCalls.Should().Be(0, "its client keeps its ids");

        await _hotel.Service.DeployAsync(release.Id, true, ClientReleaseHotel.STAFF, Ct);
        await _hotel.JobAsync(x => x.Phase.StartsWith("Waiting for the hook"), Ct);
        var waiting = _hotel.Manifests.Slots[PacketManifestSlot.Pending].Revision;

        _hotel.Web.HookCalls.Should().Be(1);
        ClientReleaseHotel.RevisionOf(play).Should().Be(spoken);
        (await _hotel.Service.ReportBuildAsync("TURBO-other", Ct))
            .Should()
            .Be(ClientBuildReport.OtherIds);

        (await _hotel.Service.ReportBuildAsync(waiting, Ct))
            .Should()
            .Be(ClientBuildReport.Changing);
        (await _hotel.JobAsync(Ct)).Error.Should().BeNull();

        _hotel.Protocol.Revision.Should().Be(waiting);
        ClientReleaseHotel.RevisionOf(play).Should().Be(waiting);
    }

    [Fact]
    public async Task A_build_from_elsewhere_with_the_waiting_ids_takes_the_hotels_own_targets_along()
    {
        var play = await _hotel.AddTargetAsync("play", Ct);
        var release = await _hotel.AddReleaseAsync("one", Ct);
        await _hotel.DeployAsync(release.Id, shuffle: false, Ct);
        await _hotel.Service.ShuffleAsync(Ct);
        var waiting = _hotel.Manifests.Slots[PacketManifestSlot.Pending].Revision;

        await _hotel.Service.ReportBuildAsync(waiting, Ct);
        (await _hotel.JobAsync(Ct)).Error.Should().BeNull();

        _hotel.Protocol.Revision.Should().Be(waiting);
        ClientReleaseHotel.RevisionOf(play).Should().Be(waiting);
        (await _hotel.Service.ReportBuildAsync(waiting, Ct))
            .Should()
            .Be(ClientBuildReport.NothingToDo);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_release_a_build_sends_goes_live_by_itself_only_when_the_hotel_says_so(
        bool deploy,
        bool shuffle
    )
    {
        await _hotel.AddTargetAsync("play", Ct);
        var spoken = _hotel.Protocol.Revision;
        _hotel.Config.Set(
            new ClientUpdateConfig
            {
                DeployOnArrival = deploy,
                ShuffleOnRelease = shuffle,
                ReloadNoticeSeconds = 0,
                PageCheckSeconds = 0,
            }
        );
        var release = await _hotel.AddReleaseAsync("one", Ct);

        var said = await _hotel.Service.DeployArrivedAsync(release.Id, Ct);

        if (deploy)
            (await _hotel.JobAsync(Ct)).Error.Should().BeNull();

        said.Should().Contain(deploy ? "is deploying it" : "Deploy it in the panel");
        (await _hotel.Service.ListReleasesAsync(Ct)).Single().Live.Should().Be(deploy);
        (_hotel.Protocol.Revision != spoken).Should().Be(shuffle);
    }

    [Fact]
    public async Task As_many_published_releases_are_listed_as_the_hotel_says_and_one_that_waits()
    {
        await _hotel.AddTargetAsync("play", Ct);
        _hotel.Config.Set(
            new ClientUpdateConfig
            {
                KeepReleases = 2,
                ReloadNoticeSeconds = 0,
                PageCheckSeconds = 0,
            }
        );

        foreach (var build in new[] { "one", "two", "three" })
            await _hotel.DeployAsync(
                (await _hotel.AddReleaseAsync(build, Ct)).Id,
                shuffle: false,
                Ct
            );

        await _hotel.AddReleaseAsync("four", Ct);
        var five = await _hotel.AddReleaseAsync("five", Ct);
        var listed = await _hotel.Service.ListReleasesAsync(Ct);

        listed.Select(x => x.Build).Should().Equal("five", "three", "two");
        _hotel.Stored.Should().Equal(listed[1].Id, five.Id);

        (await _hotel.Service.DeleteReleaseAsync(five.Id, Ct)).Should().BeTrue();

        _hotel.Stored.Should().Equal(listed[1].Id);
    }

    [Fact]
    public async Task A_server_that_starts_lets_go_of_what_an_earlier_one_kept()
    {
        await _hotel.AddTargetAsync("play", Ct);
        var one = await _hotel.AddReleaseAsync("one", Ct);
        await _hotel.DeployAsync(one.Id, shuffle: false, Ct);
        var two = await _hotel.AddReleaseAsync("two", Ct);
        await _hotel.DeployAsync(two.Id, shuffle: false, Ct);
        var cutOff = await _hotel.AddReleaseAsync("cut-off", Ct);
        await File.WriteAllTextAsync(
            Path.Combine(_hotel.ReleaseFolder, $"{one.Id}.zip"),
            "kept to roll back to",
            Ct
        );
        await using (var db = await _hotel.Db.CreateDbContextAsync(Ct))
            await db
                .ClientReleases.Where(x => x.Id == cutOff.Id)
                .ExecuteUpdateAsync(
                    x => x.SetProperty(r => r.Source, ClientReleaseSource.Repository),
                    Ct
                );

        await _hotel.Service.TidyAsync(Ct);

        _hotel.Stored.Should().Equal(two.Id);
        (await _hotel.Service.ListReleasesAsync(Ct))
            .Select(x => x.Build)
            .Should()
            .Equal("two", "one");
    }

    [Fact]
    public async Task A_target_pointed_elsewhere_is_a_new_place()
    {
        await _hotel.AddTargetAsync("play", Ct);
        var release = await _hotel.AddReleaseAsync("one", Ct);
        await _hotel.DeployAsync(release.Id, shuffle: false, Ct);
        var target = (await _hotel.Service.ListTargetsAsync(Ct)).Single();
        var other = Path.Combine(Path.GetDirectoryName(target.RemotePath)!, "other");
        Directory.CreateDirectory(other);
        _hotel.Web.Folders["play.test"] = other;

        target.Revision.Should().Be(_hotel.Protocol.Revision);

        var moved = await _hotel.Service.UpdateTargetAsync(
            target.Id,
            ClientReleaseHotel.EditOf("play", other),
            Ct
        );

        moved!.Revision.Should().BeNull();
        moved.PublishedAt.Should().BeNull();
        (await _hotel.DeployAsync(null, shuffle: false, Ct)).Error.Should().BeNull();
        FilesIn(other).Should().Contain(["index.html", "assets/vendor-1.js"]);
    }

    private static string[] FilesIn(string folder) =>
        [
            .. Directory
                .EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                .Select(x => Path.GetRelativePath(folder, x).Replace('\\', '/')),
        ];
}
