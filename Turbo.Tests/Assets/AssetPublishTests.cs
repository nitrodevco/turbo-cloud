using System.Text;
using FluentAssertions;
using Turbo.Gamedata.Assets.Publishing;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Xunit;

namespace Turbo.Tests.Assets;

/// <summary>
/// Publishing bundles to a folder target, end to end through the real store, jobs and publish
/// service: the first publish sends everything and records it, the next sends only what changed,
/// "delete removed" takes away what the hotel dropped, a dry run only counts and names the files, and each publish is
/// kept in the target's history.
/// </summary>
public sealed class AssetPublishTests : IDisposable
{
    private readonly AssetPublishHotel _hotel = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _hotel.Dispose();

    [Fact]
    public async Task The_first_publish_sends_every_bundle_and_records_it()
    {
        await _hotel.PutBundleAsync("chair", Bytes("chair", 300), Ct);
        await _hotel.PutBundleAsync("table", Bytes("table", 900), Ct);
        await _hotel.PutBundleAsync("lamp", Bytes("lamp", 50), Ct);
        var target = await _hotel.AddFolderTargetAsync(Ct);

        target.Pending.Should().Be(3);

        var job = await _hotel.PublishAsync(target.Id, Ct);

        job.Status.Should().Be(AssetJobStatus.Done);
        job.Kind.Should().Be(AssetJobKind.Publish);
        job.Title.Should().Be("Publish to Web root");
        job.Failed.Should().Be(0);

        foreach (var (name, size) in new[] { ("chair", 300), ("table", 900), ("lamp", 50) })
            (await File.ReadAllBytesAsync(_hotel.TargetFileOf(name), Ct))
                .Should()
                .Equal(Bytes(name, size));

        Directory
            .EnumerateFiles(_hotel.TargetFolder, "*.part", SearchOption.AllDirectories)
            .Should()
            .BeEmpty();
        (await _hotel.RecordedAsync(target.Id, Ct))
            .Keys.Should()
            .BeEquivalentTo(
                "bundled/furniture/chair.nitro",
                "bundled/furniture/table.nitro",
                "bundled/furniture/lamp.nitro"
            );
        (await _hotel.TargetAsync(target.Id, Ct)).Pending.Should().Be(0);

        var entry = (await _hotel.Publishing.GetHistoryAsync(target.Id, Ct))!.Single();

        entry.Uploaded.Should().Be(3);
        entry.Skipped.Should().Be(0);
        entry.Bytes.Should().Be(1250);
        entry.DryRun.Should().BeFalse();
        entry.PlayerId.Should().Be(AssetPublishHotel.STAFF.Value);
        entry.Error.Should().BeNull();
        entry.FinishedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task A_second_publish_sends_nothing_and_a_changed_bundle_alone_is_sent_again()
    {
        await _hotel.PutBundleAsync("chair", Bytes("chair", 300), Ct);
        await _hotel.PutBundleAsync("table", Bytes("table", 900), Ct);
        var target = await _hotel.AddFolderTargetAsync(Ct);
        await _hotel.PublishAsync(target.Id, Ct);

        // Changed on the target behind the hotel's back: a publish that sent it again would undo this.
        await File.WriteAllTextAsync(_hotel.TargetFileOf("table"), "left alone", Ct);

        var again = await _hotel.PublishAsync(target.Id, Ct);

        again.Status.Should().Be(AssetJobStatus.Done);
        (await File.ReadAllTextAsync(_hotel.TargetFileOf("table"), Ct)).Should().Be("left alone");

        await _hotel.PutBundleAsync("chair", Bytes("chair-v2", 400), Ct);
        (await _hotel.TargetAsync(target.Id, Ct)).Pending.Should().Be(1);

        await _hotel.PublishAsync(target.Id, Ct);

        (await File.ReadAllBytesAsync(_hotel.TargetFileOf("chair"), Ct))
            .Should()
            .Equal(Bytes("chair-v2", 400));
        (await File.ReadAllTextAsync(_hotel.TargetFileOf("table"), Ct)).Should().Be("left alone");

        var history = (await _hotel.Publishing.GetHistoryAsync(target.Id, Ct))!;

        history.Select(x => (x.Uploaded, x.Skipped)).Should().Equal((1, 1), (0, 2), (2, 0));
    }

    [Fact]
    public async Task A_file_gone_from_the_target_is_sent_again_though_it_was_recorded()
    {
        await _hotel.PutBundleAsync("chair", Bytes("chair", 300), Ct);
        await _hotel.PutBundleAsync("table", Bytes("table", 900), Ct);
        var target = await _hotel.AddFolderTargetAsync(Ct);
        await _hotel.PublishAsync(target.Id, Ct);

        // Removed on the target behind the hotel's back (nitrodev 2026-10-22: 14 catalog pictures
        // recorded as sent answered 404 for days, and every publish counted them as there).
        File.Delete(_hotel.TargetFileOf("table"));

        var dry = await _hotel.PublishAsync(target.Id, Ct, dryRun: true);

        dry.Result.Should()
            .StartWith("1 to send")
            .And.Contain("1 already there")
            .And.EndWith("1 gone from the target");
        dry.Log.Should().Contain("gone from the target: bundled/furniture/table.nitro (900 B)");
        File.Exists(_hotel.TargetFileOf("table")).Should().BeFalse("a dry run sends nothing");

        var job = await _hotel.PublishAsync(target.Id, Ct);

        job.Status.Should().Be(AssetJobStatus.Done);
        (await File.ReadAllBytesAsync(_hotel.TargetFileOf("table"), Ct))
            .Should()
            .Equal(Bytes("table", 900));
        (await _hotel.RecordedAsync(target.Id, Ct)).Should().HaveCount(2);
        (await _hotel.Publishing.GetHistoryAsync(target.Id, Ct))![0].Uploaded.Should().Be(1);

        (await _hotel.PublishAsync(target.Id, Ct, dryRun: true))
            .Result.Should()
            .StartWith("0 to send");
    }

    [Fact]
    public async Task Delete_removed_takes_away_what_the_hotel_dropped_and_only_when_asked()
    {
        await _hotel.PutBundleAsync("chair", Bytes("chair", 300), Ct);
        await _hotel.PutBundleAsync("table", Bytes("table", 900), Ct);
        var target = await _hotel.AddFolderTargetAsync(Ct);
        await _hotel.PublishAsync(target.Id, Ct);

        await _hotel.DropBundleAsync("table", Ct);
        await _hotel.PublishAsync(target.Id, Ct);

        File.Exists(_hotel.TargetFileOf("table")).Should().BeTrue();

        var job = await _hotel.PublishAsync(target.Id, Ct, deleteRemoved: true);

        job.Status.Should().Be(AssetJobStatus.Done);
        File.Exists(_hotel.TargetFileOf("table")).Should().BeFalse();
        File.Exists(_hotel.TargetFileOf("chair")).Should().BeTrue();
        (await _hotel.RecordedAsync(target.Id, Ct))
            .Keys.Should()
            .Equal("bundled/furniture/chair.nitro");
        (await _hotel.Publishing.GetHistoryAsync(target.Id, Ct))![0].Deleted.Should().Be(1);
    }

    [Fact]
    public async Task A_dry_run_counts_what_would_be_sent_and_sends_nothing()
    {
        await _hotel.PutBundleAsync("chair", Bytes("chair", 300), Ct);
        await _hotel.PutBundleAsync("table", Bytes("table", 900), Ct);
        var target = await _hotel.AddFolderTargetAsync(Ct);

        var job = await _hotel.PublishAsync(target.Id, Ct, dryRun: true);

        job.Status.Should().Be(AssetJobStatus.Done);
        job.Result.Should().StartWith("2 to send").And.Contain("0 already there, 0 to delete");
        job.Log.Should()
            .Equal(
                "new: bundled/furniture/table.nitro (900 B)",
                "new: bundled/furniture/chair.nitro (300 B)",
                job.Result
            );
        Directory.EnumerateFileSystemEntries(_hotel.TargetFolder).Should().BeEmpty();
        (await _hotel.RecordedAsync(target.Id, Ct)).Should().BeEmpty();
        (await _hotel.TargetAsync(target.Id, Ct)).Pending.Should().Be(2);

        var entry = (await _hotel.Publishing.GetHistoryAsync(target.Id, Ct))!.Single();

        entry.DryRun.Should().BeTrue();
        entry.Uploaded.Should().Be(0);
        entry.FinishedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task The_pending_list_names_each_bundle_a_target_lacks_or_holds_an_older_copy_of_and_why()
    {
        // A live hotel 2026-10-26: a target said "20 pending" and nothing named the 20.
        await _hotel.PutBundleAsync("chair", Bytes("chair", 300), Ct);
        await _hotel.PutBundleAsync("table", Bytes("table", 900), Ct);
        var target = await _hotel.AddFolderTargetAsync(Ct);
        await _hotel.PublishAsync(target.Id, Ct);
        await _hotel.PutBundleAsync("chair", Bytes("chair-v2", 400), Ct);
        await _hotel.PutBundleAsync("sofa", Bytes("sofa", 50), Ct);

        var pending = (await _hotel.Publishing.GetPendingAsync(target.Id, null, 0, Ct))!;

        pending
            .Items.Select(x => (x.File.Path, x.File.Size, x.Change))
            .Should()
            .Equal(
                ("bundled/furniture/chair.nitro", 400L, AssetPublishChange.Changed),
                ("bundled/furniture/sofa.nitro", 50L, AssetPublishChange.New)
            );
        (pending.Count, pending.Matched, pending.Bytes, pending.New, pending.Changed)
            .Should()
            .Be((2, 2, 450L, 1, 1));
        (await _hotel.TargetAsync(target.Id, Ct)).Pending.Should().Be(pending.Count);

        var searched = (await _hotel.Publishing.GetPendingAsync(target.Id, " SOFA ", 0, Ct))!;

        searched.Items.Should().ContainSingle().Which.File.Name.Should().Be("sofa");
        (searched.Matched, searched.Count).Should().Be((1, 2));
        (await _hotel.Publishing.GetPendingAsync(target.Id + 1, null, 0, Ct)).Should().BeNull();
    }

    [Fact]
    public async Task A_file_that_fails_is_logged_and_counted_while_the_rest_are_sent()
    {
        await _hotel.PutBundleAsync("chair", Bytes("chair", 300), Ct);
        await _hotel.PutBundleAsync("table", Bytes("table", 900), Ct);
        // Its row says it has a file; the folder doesn't.
        File.Delete(_hotel.Store.FullPathOf(AssetBundleKind.Furniture, "table"));
        var target = await _hotel.AddFolderTargetAsync(Ct);

        var job = await _hotel.PublishAsync(target.Id, Ct);

        job.Status.Should().Be(AssetJobStatus.Done);
        job.Failed.Should().Be(1);
        job.Log.Should().ContainSingle(x => x.StartsWith("bundled/furniture/table.nitro"));
        File.Exists(_hotel.TargetFileOf("chair")).Should().BeTrue();
        (await _hotel.RecordedAsync(target.Id, Ct))
            .Keys.Should()
            .Equal("bundled/furniture/chair.nitro");

        var entry = (await _hotel.Publishing.GetHistoryAsync(target.Id, Ct))!.Single();

        entry.Uploaded.Should().Be(1);
        // Why, too: the first file that failed and its reason, not the count alone.
        entry
            .Error.Should()
            .Contain("1 files")
            .And.Contain("bundled/furniture/table.nitro")
            .And.Contain("table.nitro'");
    }

    [Fact]
    public async Task A_target_that_cannot_be_reached_fails_the_publish_and_says_why_in_its_history()
    {
        await _hotel.PutBundleAsync("chair", Bytes("chair", 300), Ct);
        var missing = Path.Combine(_hotel.TargetFolder, "not-there");
        var target = await _hotel.AddFolderTargetAsync(Ct, missing);

        var job = await _hotel.PublishAsync(target.Id, Ct);

        job.Status.Should().Be(AssetJobStatus.Failed);
        job.Error.Should().Contain(missing);

        var entry = (await _hotel.Publishing.GetHistoryAsync(target.Id, Ct))!.Single();

        entry.Error.Should().Contain(missing);
        entry.FinishedAt.Should().NotBeNull();
        (await _hotel.TargetAsync(target.Id, Ct)).LastPublish!.Id.Should().Be(entry.Id);
    }

    [Fact]
    public async Task Testing_a_target_connects_and_lists_its_folder_or_says_why_not()
    {
        var target = await _hotel.AddFolderTargetAsync(Ct);
        var missing = await _hotel.AddFolderTargetAsync(
            Ct,
            Path.Combine(_hotel.TargetFolder, "not-there")
        );

        (await _hotel.Publishing.TestAsync(target.Id, Ct))!.Ok.Should().BeTrue();

        var refused = (await _hotel.Publishing.TestAsync(missing.Id, Ct))!;

        refused.Ok.Should().BeFalse();
        refused.Message.Should().Contain("not-there");
    }

    [Fact]
    public async Task A_password_is_kept_when_left_out_removed_when_emptied_and_never_shown()
    {
        var target = await _hotel.Publishing.CreateTargetAsync(Ftp("secret"), Ct);

        target.HasPassword.Should().BeTrue();

        (await _hotel.Publishing.UpdateTargetAsync(target.Id, Ftp(null), Ct))!
            .HasPassword.Should()
            .BeTrue();
        (await _hotel.Publishing.UpdateTargetAsync(target.Id, Ftp(""), Ct))!
            .HasPassword.Should()
            .BeFalse();
    }

    /// <summary>
    /// A password left out of an edit is kept, so a target pointed at another server handed that
    /// server the password of the real one at the next test or publish.
    /// </summary>
    [Theory]
    [InlineData("elsewhere.example.com", 0, PublishProtocol.Ftp, false)]
    [InlineData("ftp.example.com", 2121, PublishProtocol.Ftp, false)]
    [InlineData("ftp.example.com", 0, PublishProtocol.Sftp, false)]
    [InlineData("FTP.example.com", 0, PublishProtocol.Ftp, true)]
    public async Task A_saved_password_stays_with_the_server_it_was_saved_for(
        string host,
        int port,
        PublishProtocol protocol,
        bool kept
    )
    {
        var target = await _hotel.Publishing.CreateTargetAsync(Ftp("secret"), Ct);
        var moved = Ftp(null) with { Host = host, Port = port, Protocol = protocol };

        (await _hotel.Publishing.UpdateTargetAsync(target.Id, moved, Ct))!
            .HasPassword.Should()
            .Be(kept);
        (await _hotel.Publishing.UpdateTargetAsync(target.Id, moved with { Password = "new" }, Ct))!
            .HasPassword.Should()
            .BeTrue();
    }

    [Theory]
    [InlineData("", PublishProtocol.Folder, "", "C:/web")]
    [InlineData(
        "A name far too long for a publish target to have, it keeps going on and on",
        PublishProtocol.Folder,
        "",
        "C:/web"
    )]
    [InlineData("Live", PublishProtocol.Ftp, "", "/web")]
    [InlineData("Live", PublishProtocol.Folder, "", "relative/web")]
    [InlineData("Live", (PublishProtocol)9, "host", "/web")]
    public async Task A_target_that_could_not_work_is_refused_with_why(
        string name,
        PublishProtocol protocol,
        string host,
        string remotePath
    )
    {
        var create = () =>
            _hotel.Publishing.CreateTargetAsync(
                new PublishTargetEdit
                {
                    Name = name,
                    Protocol = protocol,
                    Host = host,
                    RemotePath = remotePath,
                },
                Ct
            );

        (await create.Should().ThrowAsync<ArgumentException>()).Which.Message.Should().NotBeEmpty();
        (await _hotel.Publishing.ListTargetsAsync(Ct)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    public async Task The_folder_the_server_keeps_its_own_files_in_is_no_target(string above)
    {
        var folder = Path.GetFullPath(Path.Combine(_hotel.Store.Root, above));

        var add = () => _hotel.AddFolderTargetAsync(Ct, folder);

        // The key passwords are sealed with is in there, and players would be served it.
        (await add.Should().ThrowAsync<ArgumentException>())
            .Which.Message.Should()
            .Contain("a folder of its own");
        (await _hotel.Publishing.ListTargetsAsync(Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task Forgetting_the_host_key_and_deleting_a_target_answer_false_for_one_that_is_not_there()
    {
        (await _hotel.Publishing.ForgetHostKeyAsync(404, Ct)).Should().BeFalse();
        (await _hotel.Publishing.DeleteTargetAsync(404, Ct)).Should().BeFalse();
        (await _hotel.Publishing.GetHistoryAsync(404, Ct)).Should().BeNull();
    }

    [Fact]
    public async Task A_deleted_target_takes_its_records_and_history_with_it()
    {
        await _hotel.PutBundleAsync("chair", Bytes("chair", 300), Ct);
        var target = await _hotel.AddFolderTargetAsync(Ct);
        await _hotel.PublishAsync(target.Id, Ct);

        (await _hotel.Publishing.DeleteTargetAsync(target.Id, Ct)).Should().BeTrue();

        (await _hotel.Publishing.ListTargetsAsync(Ct)).Should().BeEmpty();
        (await _hotel.RecordedAsync(target.Id, Ct)).Should().BeEmpty();
    }

    [Fact]
    public void Remote_paths_join_under_the_target_folder_with_forward_slashes()
    {
        RemotePaths.Join("/var/www/", "bundled/pet").Should().Be("/var/www/bundled/pet");
        RemotePaths.Join("", "bundled/pet").Should().Be("bundled/pet");
        RemotePaths.Join("/", "bundled").Should().Be("/bundled");
        RemotePaths.Join("/var/www", "").Should().Be("/var/www");
        RemotePaths.Join("", "").Should().Be(".");
        RemotePaths
            .Ancestry("/var/www/bundled")
            .Should()
            .Equal("/var", "/var/www", "/var/www/bundled");
        RemotePaths.Ancestry("www/bundled").Should().Equal("www", "www/bundled");
    }

    private static PublishTargetEdit Ftp(string? password) =>
        new()
        {
            Name = "Live",
            Protocol = PublishProtocol.Ftp,
            Host = "ftp.example.com",
            User = "assets",
            Password = password,
            RemotePath = "/web",
        };

    /// <summary>A bundle's bytes: its name repeated to the size.</summary>
    private static byte[] Bytes(string name, int size)
    {
        var bytes = new byte[size];
        var source = Encoding.ASCII.GetBytes(name);

        for (var i = 0; i < size; i++)
            bytes[i] = source[i % source.Length];

        return bytes;
    }
}
