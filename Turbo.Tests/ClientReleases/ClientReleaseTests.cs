using System.IO.Compression;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Turbo.Crypto.Configuration;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.ClientReleases.Enums;
using Turbo.Primitives.Messages.Outgoing.Handshake;
using Turbo.Primitives.Messages.Outgoing.Notifications;
using Turbo.Primitives.Networking.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.ClientReleases;

/// <summary>
/// Publishing the hotel's client (<c>docs/client-releases.md</c>): one build made the hotel's own
/// without building it again, at every target or at none, with the packet ids and the key changing
/// once it is there.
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

        (await _hotel.DeployAsync("one", Ct)).Error.Should().BeNull();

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

        (await _hotel.DeployAsync("one", Ct)).Log.Should().NotContain(x => x.Contains("PublicUrl"));

        _hotel.Fakes.Handlers["get_PublicUrl"] = _ => "";

        (await _hotel.PublishAgainAsync(Ct))
            .Log.Should()
            .ContainSingle(x => x.Contains("Turbo:Gamedata:PublicUrl is empty"));
    }

    [Fact]
    public async Task A_release_was_built_when_the_servers_clock_says_whatever_the_databases_does()
    {
        var clock = new ManualTimeProvider(ManualTimeProvider.FixedStart);
        using var hotel = new ClientReleaseHotel { Clock = clock };
        await hotel.RestartAsync(Ct);
        await hotel.AddTargetAsync("play", Ct);

        await hotel.DeployAsync("one", Ct);

        (await hotel.Service.ListReleasesAsync(Ct))
            .Should()
            .ContainSingle()
            .Which.CreatedAt.Should()
            .Be(clock.GetUtcNow().UtcDateTime);
    }

    [Fact]
    public async Task Publishing_again_changes_the_ids_and_the_key_with_the_page_too()
    {
        _hotel.Crypto.Set(new CryptoConfig { Enabled = true });
        var play = await _hotel.AddTargetAsync("play", Ct);
        await _hotel.DeployAsync("one", Ct);
        var before = ClientReleaseHotel.PacketsOf(play);
        _hotel.Shuffles(true);

        // The same build again: nothing is built for the new ids.
        var job = await _hotel.PublishAgainAsync(Ct);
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
    public async Task New_ids_are_spoken_only_once_players_load_the_client_at_every_target()
    {
        var folders = new[]
        {
            await _hotel.AddTargetAsync("a", Ct),
            await _hotel.AddTargetAsync("b", Ct),
        };
        _hotel.Shuffles(true);
        await _hotel.DeployAsync("one", Ct);
        var spoken = _hotel.Protocol.Revision;
        var asked = new List<(string Address, string Spoken, int Switched)>();
        _hotel.Web.Asked = x =>
            asked.Add(
                (
                    x.ToString(),
                    _hotel.Protocol.Revision,
                    folders.Count(f => ClientReleaseHotel.Read(f).Contains("index-two.js"))
                )
            );

        (await _hotel.DeployAsync("two", Ct)).Error.Should().BeNull();

        asked.Should().OnlyContain(x => x.Spoken == spoken, "every look at a target comes first");
        asked
            .Where(x => x.Address is "https://a.test/" or "https://b.test/")
            .Should()
            .HaveCount(2)
            .And.OnlyContain(x => x.Switched == 2);
        _hotel.Protocol.Revision.Should().NotBe(spoken);
        folders.Select(ClientReleaseHotel.RevisionOf).Should().AllBe(_hotel.Protocol.Revision);
    }

    [Fact]
    public async Task When_one_target_fails_every_target_and_the_ids_stay_as_they_were()
    {
        var first = await _hotel.AddTargetAsync("a", Ct);
        var second = await _hotel.AddTargetAsync("b", Ct);
        var one = await _hotel.DeployAsync("one", Ct);
        var page = ClientReleaseHotel.Read(first);
        var spoken = _hotel.Protocol.Revision;
        _hotel.Shuffles(true);

        // The second one's cache does not let go of its page, which only a look at it can tell.
        _hotel.Web.Cached["b.test"] = page;
        var failed = await _hotel.DeployAsync("two", Ct);

        failed
            .Error.Should()
            .Contain("https://b.test/")
            .And.Contain("Nothing was changed for players");

        foreach (var folder in new[] { first, second })
        {
            ClientReleaseHotel.Read(folder).Should().Be(page);
            ClientReleaseHotel.Read(folder, "config/nitro-config.json").Should().Contain("one");
        }

        _hotel.Protocol.Revision.Should().Be(spoken);
        _hotel.SessionCalls.Should().BeEmpty();
        (await _hotel.Service.ListReleasesAsync(Ct)).Single().Id.Should().Be(one.ReleaseId);

        // What it drew is nobody's: the next deploy draws others, and one that doesn't shuffle has
        // the ids spoken now.
        var drawn = _hotel.Manifests.Slots[PacketManifestSlot.Pending].Revision;
        _hotel.Web.Cached.Clear();
        _hotel.Shuffles(false);
        (await _hotel.DeployAsync("two", Ct)).Error.Should().BeNull();
        ClientReleaseHotel.RevisionOf(second).Should().Be(spoken);

        _hotel.Shuffles(true);
        (await _hotel.DeployAsync("three", Ct)).Error.Should().BeNull();
        _hotel.Protocol.Revision.Should().NotBe(spoken).And.NotBe(drawn);
        ClientReleaseHotel.RevisionOf(second).Should().Be(_hotel.Protocol.Revision);
    }

    [Fact]
    public async Task New_files_that_players_cannot_load_stop_a_deploy_before_anything_is_replaced()
    {
        var play = await _hotel.AddTargetAsync("play", Ct);
        _hotel.Web.Folders["play.test"] = "another-folder";

        (await _hotel.DeployAsync("one", Ct))
            .Error.Should()
            .Contain("https://play.test/assets/hotel-")
            .And.Contain("404");
        FilesIn(play).Should().NotContain("index.html");
    }

    [Fact]
    public async Task Only_the_live_release_keeps_its_files_and_one_before_it_stays_listed()
    {
        await _hotel.AddTargetAsync("play", Ct);
        var one = (await _hotel.DeployAsync("one", Ct)).ReleaseId;
        _hotel.Stored.Should().Equal(one);

        var two = (await _hotel.DeployAsync("two", Ct)).ReleaseId;

        _hotel.Stored.Should().Equal(two);
        (await _hotel.Service.ListReleasesAsync(Ct))
            .Should()
            .SatisfyRespectively(
                x => (x.Id, x.Live, x.Problem).Should().Be((two, true, (string?)null)),
                x => (x.Id, x.Live, x.Problem).Should().Be((one, false, (string?)null))
            );
    }

    [Fact]
    public async Task There_is_nothing_to_publish_again_before_a_client_is_live_or_without_a_target()
    {
        (await Refused()).Should().Contain("No client is live yet");

        await _hotel.AddTargetAsync("play", Ct);
        await _hotel.DeployAsync("one", Ct);
        await _hotel.Service.DeleteTargetAsync(1, Ct);

        (await Refused()).Should().Contain("Add a target first");

        async Task<string> Refused() =>
            (
                await _hotel
                    .Service.Invoking(x => x.PublishAgainAsync(ClientReleaseHotel.STAFF, Ct))
                    .Should()
                    .ThrowAsync<InvalidOperationException>()
            )
                .Which
                .Message;
    }

    [Fact]
    public async Task A_client_with_a_packet_this_server_lacks_is_neither_deployed_nor_kept()
    {
        await _hotel.AddTargetAsync("play", Ct);
        _hotel.Shuffles(true);

        (await _hotel.DeployAsync(ClientReleaseHotel.Files("newer", "PacketOfTomorrowMessage"), Ct))
            .Error.Should()
            .Contain("PacketOfTomorrowMessage");
        _hotel.Stored.Should().BeEmpty();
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
        };

    [Theory]
    [MemberData(nameof(Unusable))]
    public async Task What_a_build_leaves_that_is_no_client_is_refused(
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
                .Invoking(x => x.AddReleaseAsync(files, Ct))
                .Should()
                .ThrowAsync<ArgumentException>(what)
        ).WithMessage($"*{why}*");
        Directory.EnumerateFiles(_hotel.ReleaseFolder).Should().BeEmpty();
    }

    /// <summary>Staff uploaded those before the hotel built its own, and one may still be live.</summary>
    [Fact]
    public async Task A_live_zip_with_the_build_in_a_folder_can_still_be_published_again()
    {
        var play = await _hotel.AddTargetAsync("play", Ct);
        var release = (await _hotel.DeployAsync("one", Ct)).ReleaseId;
        var path = Path.Combine(_hotel.ReleaseFolder, $"{release}.zip");
        File.Delete(path);

        await using (var zip = await ZipFile.OpenAsync(path, ZipArchiveMode.Create, Ct))
            foreach (var (name, content) in ClientReleaseHotel.Files("uploaded"))
            {
                await using var writer = new StreamWriter(
                    await zip.CreateEntry($"dist\\{name.Replace('/', '\\')}").OpenAsync(Ct)
                );
                await writer.WriteAsync(content);
            }

        (await _hotel.PublishAgainAsync(Ct)).Error.Should().BeNull();

        FilesIn(play).Should().Contain("assets/index-uploaded.js");
    }

    [Fact]
    public async Task Files_no_client_uses_go_after_a_while_and_only_the_hotels_own()
    {
        var play = await _hotel.AddTargetAsync("play", Ct);
        await File.WriteAllTextAsync(Path.Combine(play, "robots.txt"), "staff's own", Ct);
        await _hotel.DeployAsync("one", Ct);
        await _hotel.DeployAsync("two", Ct);

        // A page opened before still loads parts of its own build.
        FilesIn(play).Should().Contain("assets/index-one.js");

        await using (var db = await _hotel.Db.CreateDbContextAsync(Ct))
            await db
                .ClientPublishedFiles.Where(x => x.UnusedSince != null)
                .ExecuteUpdateAsync(
                    x => x.SetProperty(f => f.UnusedSince, DateTime.UtcNow.AddDays(-8)),
                    Ct
                );

        await _hotel.PublishAgainAsync(Ct);

        FilesIn(play)
            .Should()
            .NotContain("assets/index-one.js")
            .And.Contain(["assets/index-two.js", "assets/vendor-1.js", "robots.txt"]);
    }

    [Fact]
    public async Task Stopped_while_players_are_warned_nothing_changes()
    {
        var play = await _hotel.AddTargetAsync("play", Ct);
        await _hotel.DeployAsync("one", Ct);
        var page = ClientReleaseHotel.Read(play);
        var spoken = _hotel.Protocol.Revision;
        _hotel.Config.Set(ClientReleaseHotel.ConfigOf(shuffle: true, notice: 600));

        await _hotel.Service.PublishAgainAsync(ClientReleaseHotel.STAFF, Ct);
        await _hotel.JobAsync(x => x.Phase == "Warning players", Ct);
        _hotel.Service.CancelJob().Should().BeTrue();
        (await _hotel.JobAsync(Ct)).Status.Should().Be(ClientJobStatus.Canceled);

        ClientReleaseHotel.Read(play).Should().Be(page);
        _hotel.Protocol.Revision.Should().Be(spoken);
    }

    [Fact]
    public async Task Everyone_is_warned_then_disconnected_for_new_ids()
    {
        await _hotel.AddTargetAsync("play", Ct);
        _hotel.Config.Set(ClientReleaseHotel.ConfigOf(shuffle: true, notice: 1));

        (await _hotel.DeployAsync("one", Ct)).Error.Should().BeNull();

        _hotel
            .Fakes.SentToPlayer<HabboBroadcastMessageComposer>(ClientReleaseHotel.PLAYER)
            .Should()
            .ContainSingle()
            .Which.Message.Should()
            .Contain("1 seconds");
        _hotel.SessionCalls.Should().Equal("SendComposerAsync", "CloseSessionAsync");
        _hotel
            .Fakes.Log.Calls.Single(x => x.Key is "open" && x.Method == "SendComposerAsync")
            .Args[0]
            .Should()
            .BeEquivalentTo(
                new DisconnectReasonEventMessageComposer
                {
                    Reason = DisconnectReasonEventMessageComposer.IncompatibleClientVersion,
                }
            );
    }

    [Fact]
    public async Task A_server_whose_packets_changed_publishes_the_live_client_again_as_it_starts()
    {
        var play = await _hotel.AddTargetAsync("play", Ct);
        _hotel.Shuffles(true);
        await _hotel.DeployAsync("one", Ct);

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
        var spoken = _hotel.Protocol.Revision;

        spoken.Should().NotBe(stored.Revision);
        ClientReleaseHotel.RevisionOf(play).Should().Be(stored.Revision);

        (await _hotel.Service.RepublishStaleAsync(Ct)).Should().NotBeNull();
        (await _hotel.JobAsync(Ct)).Error.Should().BeNull();

        ClientReleaseHotel.RevisionOf(play).Should().Be(spoken);
        _hotel.Protocol.Revision.Should().Be(spoken, "nobody is disconnected for it");
    }

    [Fact]
    public async Task A_hotel_that_moved_gives_the_live_client_its_new_address_as_it_starts()
    {
        var play = await _hotel.AddTargetAsync("play", Ct);
        await _hotel.DeployAsync("one", Ct);
        _hotel.Fakes.Handlers["get_PublicUrl"] = _ => "https://moved.test/gamedata";

        await _hotel.Service.PublishAgainAtStartAsync(Ct);
        await _hotel.RestartAsync(Ct);
        (await _hotel.Service.RepublishStaleAsync(Ct)).Should().NotBeNull();
        (await _hotel.JobAsync(Ct)).Error.Should().BeNull();

        ClientReleaseHotel
            .Read(play, ClientReleaseHotel.HotelFileOf(play))
            .Should()
            .Contain("https://moved.test/gamedata/external_variables/0");
        (await _hotel.Service.RepublishStaleAsync(Ct)).Should().BeNull("once is enough");
    }

    [Fact]
    public async Task As_many_published_releases_are_listed_as_the_hotel_says()
    {
        await _hotel.AddTargetAsync("play", Ct);
        _hotel.Config.Set(
            new ClientUpdateConfig
            {
                KeepReleases = 2,
                ShuffleOnRelease = false,
                PageCheckSeconds = 0,
            }
        );

        foreach (var build in new[] { "one", "two", "three" })
            await _hotel.DeployAsync(build, Ct);

        (await _hotel.Service.ListReleasesAsync(Ct))
            .Select(x => x.Build)
            .Should()
            .Equal("three", "two");
    }

    [Fact]
    public async Task A_server_that_starts_lets_go_of_what_an_earlier_one_kept()
    {
        await _hotel.AddTargetAsync("play", Ct);
        var one = (await _hotel.DeployAsync("one", Ct)).ReleaseId;
        var two = (await _hotel.DeployAsync("two", Ct)).ReleaseId;
        await File.WriteAllTextAsync(
            Path.Combine(_hotel.ReleaseFolder, $"{one}.zip"),
            "kept to roll back to",
            Ct
        );
        await _hotel.AddReleaseAsync(ClientReleaseHotel.Files("cut-off"), Ct);

        await _hotel.Service.TidyAsync(Ct);

        _hotel.Stored.Should().Equal(two);
        (await _hotel.Service.ListReleasesAsync(Ct))
            .Select(x => x.Build)
            .Should()
            .Equal("two", "one");
        await using var db = await _hotel.Db.CreateDbContextAsync(Ct);
        (await db.ClientReleases.CountAsync(Ct)).Should().Be(2);
    }

    [Fact]
    public async Task A_target_pointed_elsewhere_is_a_new_place()
    {
        await _hotel.AddTargetAsync("play", Ct);
        await _hotel.DeployAsync("one", Ct);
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
        (await _hotel.PublishAgainAsync(Ct)).Error.Should().BeNull();
        FilesIn(other).Should().Contain(["index.html", "assets/vendor-1.js"]);
    }

    private static string[] FilesIn(string folder) =>
        [
            .. Directory
                .EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                .Select(x => Path.GetRelativePath(folder, x).Replace('\\', '/')),
        ];
}
