using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Plugins;
using Turbo.Plugins.Configuration;
using Turbo.Plugins.Content;
using Turbo.Plugins.Data;
using Turbo.Primitives.Players;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Plugins.Enums;
using Turbo.Runtime.AssemblyProcessing;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Primitives.Plugins.Enums.PluginContentOutcome;

namespace Turbo.Tests.Plugins;

/// <summary>
/// What a plugin's <c>content/</c> folder becomes in the hotel (<c>docs/packs.md</c>), over the
/// real plugin manager, the ledger in a relational database and a section of notes in memory:
/// installing, updating or rolling a plugin back installs its content by one set of rules, a plan
/// says what that would do and changes nothing, nothing is installed as a plugin merely loads,
/// and deleting a plugin's data takes back only the rows still as the plugin gave them.
/// </summary>
public sealed class PluginContentTests : IDisposable
{
    private const string KEY = "pack";

    private static readonly PlayerId STAFF = new(7);

    private readonly SqliteDb _db = new();
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "turbo-plugin-content-" + Guid.NewGuid().ToString("N")
    );
    private readonly NotesContentSection _notes = new();
    private readonly NotesContentSection _labels = new("labels", "Labels", 2);
    private readonly PluginAdministration _plugins;
    private readonly PluginContent _content;

    public PluginContentTests()
    {
        Directory.CreateDirectory(_folder);

        // The content finds a plugin's folder through the manager, as it does in the hotel.
        var host = new ServiceCollection()
            .AddSingleton<IContentSection>(_labels)
            .AddSingleton<IContentSection>(_notes)
            .AddSingleton(sp => new PluginManager(
                sp,
                new AssemblyProcessor([]),
                Options.Create(
                    new PluginConfig { PluginFolderPath = _folder, UploadEnabled = true }
                ),
                NullLogger<PluginManager>.Instance
            ))
            .BuildServiceProvider();
        var manager = host.GetRequiredService<PluginManager>();
        var tables = new PluginTables(
            _db,
            TestDatabaseDump.Create(),
            NullLogger<PluginTables>.Instance
        );
        var ledger = new PluginContentLedger(_db);

        _content = new PluginContent(host, ledger, NullLogger<PluginContent>.Instance);
        _plugins = new PluginAdministration(
            manager,
            tables,
            [
                tables,
                new PluginContentData(_content, ledger, NullLogger<PluginContentData>.Instance),
            ],
            NullLogger<PluginAdministration>.Instance,
            _content
        );
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _db.Dispose();

        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task Installing_a_plugin_gives_its_content_and_says_what_became_of_each_item()
    {
        _notes.Put("same", "equal");
        _notes.Put("own", "the hotel's");

        var result = await InstallAsync(
            "1.0.0",
            """
            [
              { "name": "new", "text": "added" },
              { "name": "same", "text": "equal" },
              { "name": "own", "text": "the pack's" },
              { "name": "later", "text": "waits", "needs": "chair" },
              { "name": "bad", "text": "refuse me" },
              { "text": "nameless" },
              { "name": "new", "text": "twice" },
              { "name": "odd", "colour": "red" }
            ]
            """
        );

        result.Ok.Should().BeTrue(result.Message);
        result
            .Message.Should()
            .EndWith(
                "Its content: 1 added, 1 adopted, 1 kept as the hotel's, 1 waiting, 1 refused, 3 unreadable."
            );

        var section = result.Content!.Sections.Single();

        Outcomes(result)
            .Should()
            .Equal(
                ("new", Given),
                ("same", Adopted),
                ("own", Kept),
                ("later", Waiting),
                ("bad", Refused)
            );
        section.Items[2].Reason.Should().Be("The hotel has its own, which differs.");
        section.Items[3].Missing.Should().Equal("chair");
        section.Items[4].Reason.Should().Be("Its text is refused.");
        section.Faults.Select(x => x.Item).Should().Equal("item 6", "new", "item 8");

        _notes.TextOf("new").Should().Be("added");
        _notes.TextOf("own").Should().Be("the hotel's");
        _notes.Rows.Should().HaveCount(3, "what waits or is refused is no row");

        // The ledger remembers each item, and that this version's content is in.
        var status = (await _plugins.ContentOfAsync(KEY, Ct))!;

        status.Brings.Should().Equal("notes");
        (status.Version, status.Ledger.Version).Should().Be(("1.0.0", "1.0.0"));
        Outcomes(status.Ledger)
            .Should()
            .BeEquivalentTo([
                ("new", Given),
                ("same", Adopted),
                ("own", Kept),
                ("later", Waiting),
                ("bad", Refused),
            ]);
    }

    [Fact]
    public async Task An_update_follows_what_is_as_given_and_keeps_what_staff_changed_or_removed()
    {
        await InstallAsync("1.0.0", Notes(("a", "one"), ("b", "one"), ("c", "one")));
        _notes.Put("b", "staff's");
        _notes.Remove("c");

        var pack = Notes(("a", "two"), ("b", "two"), ("c", "two"), ("d", "two"));
        var update = await InstallAsync("1.1.0", pack);

        Outcomes(update).Should().Equal(("a", Updated), ("b", Kept), ("c", Removed), ("d", Given));
        update
            .Content!.Sections[0]
            .Items[1]
            .Reason.Should()
            .Be("Staff changed it since the plugin gave it.");
        (_notes.TextOf("a"), _notes.TextOf("b"), _notes.TextOf("c"), _notes.TextOf("d"))
            .Should()
            .Be(("two", "staff's", null, "two"));

        // Installing it again changes nothing, and neither does a version that changes nothing.
        Outcomes(await RetryAsync())
            .Should()
            .Equal(("a", Unchanged), ("b", Kept), ("c", Removed), ("d", Unchanged));
        Outcomes(await InstallAsync("1.2.0", pack))
            .Should()
            .Equal(("a", Unchanged), ("b", Kept), ("c", Removed), ("d", Unchanged));

        // Told to overwrite, the plugin's value replaces staff's; what staff removed stays removed.
        Outcomes(await RetryAsync(overwrite: true))
            .Should()
            .Equal(("a", Unchanged), ("b", Updated), ("c", Removed), ("d", Unchanged));
        (_notes.TextOf("b"), _notes.TextOf("c")).Should().Be(("two", null));

        // And b follows the plugin again from there.
        Outcomes(await InstallAsync("1.3.0", Notes(("b", "three"))))
            .Should()
            .Equal(("b", Updated));
    }

    [Fact]
    public async Task Overwriting_the_hotels_own_row_ties_it_to_the_plugin_without_making_it_the_plugins()
    {
        _notes.Put("own", "the hotel's");

        var first = await InstallAsync("1.0.0", Notes(("own", "the pack's")), overwrite: true);

        Outcomes(first).Should().Equal(("own", Updated));
        _notes.TextOf("own").Should().Be("the pack's");

        // It follows the plugin from then on, as a row the plugin gave does...
        Outcomes(await InstallAsync("1.1.0", Notes(("own", "newer"))))
            .Should()
            .Equal(("own", Updated));

        // ...but the hotel had it first, so it does not go with the plugin's data.
        var gone = (await _plugins.UninstallAsync(KEY, PluginUninstallMode.DeleteData, STAFF, Ct))!;

        gone.Ok.Should().BeTrue(gone.Message);
        _notes.TextOf("own").Should().Be("newer");
    }

    [Fact]
    public async Task An_item_waits_for_what_it_names_and_is_given_when_its_content_is_installed_again()
    {
        var first = await InstallAsync(
            "1.0.0",
            """[{ "name": "later", "text": "waits", "needs": "chair" }]"""
        );

        Outcomes(first).Should().Equal(("later", Waiting));
        _notes.Rows.Should().BeEmpty();

        _notes.Has.Add("chair");

        var plan = (
            await _plugins.InstallContentAsync(
                KEY,
                _ => null,
                new PluginContentOptions(STAFF),
                dryRun: true,
                Ct
            )
        )!;

        Outcomes(plan).Should().Equal(("later", Given));
        _notes.Rows.Should().BeEmpty("a plan writes nothing");

        Outcomes(await RetryAsync()).Should().Equal(("later", Given));
        _notes.TextOf("later").Should().Be("waits");
    }

    [Fact]
    public async Task An_item_that_waited_is_given_when_what_it_names_arrives_and_nothing_else_is_touched()
    {
        await InstallAsync(
            "1.0.0",
            """
            [
              { "name": "a", "text": "one" },
              { "name": "later", "text": "waits", "needs": "chair" },
              { "name": "other", "text": "waits", "needs": "table" }
            ]
            """
        );
        // A change staff made, which an install would look at again. An arrival does not.
        _notes.Put("a", "staff's");

        var writes = _notes.Writes;

        _notes.Has.Add("chair");
        await _content.ArrivedAsync(["chair"], Ct);

        _notes.TextOf("later").Should().Be("waits");
        _notes.TextOf("other").Should().BeNull("it waits for something else");
        _notes.TextOf("a").Should().Be("staff's");
        _notes.Writes.Should().Be(writes + 1, "one batch, of the item that waited");
        Outcomes(await _content.LedgerAsync(KEY, Ct))
            .Should()
            .BeEquivalentTo([("a", Given), ("later", Given), ("other", Waiting)]);

        // Told of something nothing waits for, nothing is written.
        await _content.ArrivedAsync(["lamp"], Ct);

        _notes.Writes.Should().Be(writes + 1);
    }

    // A section's write may itself make what another item waits for, as a furniture write does.
    // Told of it inside an install, the retry is left to the install's end: starting inside it,
    // it would wait for the turn the install holds.
    [Fact]
    public async Task What_arrives_while_content_is_being_installed_is_retried_once_the_install_ends()
    {
        string? duringTheInstall = "unset";

        _notes.Writing = async () =>
        {
            _notes.Writing = null;
            _notes.Has.Add("chair");
            await _content.ArrivedAsync(["chair"], Ct);
            duringTheInstall = _notes.TextOf("later");
        };

        var install = await InstallAsync(
            "1.0.0",
            """
            [
              { "name": "a", "text": "one" },
              { "name": "later", "text": "waits", "needs": "chair" }
            ]
            """
        );

        // The install saw no chair, so its own report has the item waiting...
        Outcomes(install).Should().Equal(("a", Given), ("later", Waiting));
        duringTheInstall.Should().BeNull("the install under way is not broken into");
        // ...and it was given as the install ended.
        _notes.TextOf("later").Should().Be("waits");
        Outcomes(await _content.LedgerAsync(KEY, Ct))
            .Should()
            .Equal(("a", Given), ("later", Given));
    }

    // Uninstalled with its data kept, a plugin's folder is gone, so nothing of it is read as
    // installed any more: what was worked out from it is worked out again.
    [Fact]
    public async Task What_is_installed_is_read_from_the_folders_of_the_plugins_that_gave_it()
    {
        _notes.Put("own", "equal");
        await InstallAsync(
            "1.0.0",
            """
            [
              { "name": "a", "text": "one" },
              { "name": "own", "text": "equal" },
              { "name": "later", "text": "waits", "needs": "chair" }
            ]
            """
        );
        _notes.Remove("a");
        await RetryAsync();

        var revision = _content.Revision;

        // What staff removed is not installed; what waits and what was adopted are.
        (await _content.ItemsAsync("notes", Ct)).Select(x => x.Key).Should().Equal("own", "later");
        (await _content.ItemsAsync("labels", Ct)).Should().BeEmpty();

        (await _plugins.UninstallAsync(KEY, PluginUninstallMode.KeepData, STAFF, Ct))!
            .Ok.Should()
            .BeTrue();

        _content.Revision.Should().NotBe(revision);
        (await _content.ItemsAsync("notes", Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_plan_says_what_the_install_does_and_changes_nothing()
    {
        _notes.Put("same", "equal");
        _notes.Put("own", "the hotel's");

        var package = Package(
            "1.0.0",
            (
                "content/notes.json",
                """
                [
                  { "name": "new", "text": "added" },
                  { "name": "same", "text": "equal" },
                  { "name": "own", "text": "the pack's" },
                  { "name": "later", "text": "waits", "needs": "chair" },
                  { "name": "bad", "text": "refuse me" }
                ]
                """
            )
        );
        PluginPackage? asked = null;

        await using var planned = new MemoryStream(package);
        var plan = await _plugins.PlanInstallAsync(
            planned,
            x =>
            {
                asked = x;
                return null;
            },
            new PluginContentOptions(STAFF),
            Ct
        );

        plan.Ok.Should().BeTrue(plan.Message);
        plan.Message.Should().StartWith("pack 1.0.0 can be installed.");
        asked!.Content.Should().Equal("notes");
        (asked.HasCode, asked.Gamedata).Should().Be((false, false));

        _notes.Rows.Should().HaveCount(2);
        _notes.Writes.Should().Be(0);
        _plugins.List().Should().BeEmpty();
        Directory.EnumerateFileSystemEntries(_folder).Should().BeEmpty();
        Ledger().Should().BeEmpty();

        await using var installed = new MemoryStream(package);
        var install = await _plugins.InstallAsync(
            installed,
            _ => null,
            new PluginContentOptions(STAFF),
            Ct
        );

        Outcomes(install).Should().Equal(Outcomes(plan));
        install.Content!.Summary().Should().Be(plan.Content!.Summary());
    }

    [Fact]
    public async Task Nothing_is_installed_as_a_plugin_loads()
    {
        // A plugin put in the folder by hand: it loads, and its content waits for staff.
        var folder = Path.Combine(_folder, KEY);

        Directory.CreateDirectory(Path.Combine(folder, "content"));
        await File.WriteAllTextAsync(
            Path.Combine(folder, "manifest.json"),
            PluginPackages.Manifest(KEY, "1.0.0"),
            Ct
        );
        await File.WriteAllTextAsync(
            Path.Combine(folder, "content", "notes.json"),
            Notes(("a", "one")),
            Ct
        );

        (await _plugins.RescanAsync(Ct)).Ok.Should().BeTrue();
        (await _plugins.ReloadAsync(KEY, Ct))!.Ok.Should().BeTrue();

        _plugins.List().Single().State.Should().Be(PluginStateType.Loaded);
        _notes.Rows.Should().BeEmpty();

        var status = (await _plugins.ContentOfAsync(KEY, Ct))!;

        status.Brings.Should().Equal("notes");
        (status.Version, status.Ledger.Version).Should().Be(("1.0.0", (string?)null));

        Outcomes(await RetryAsync()).Should().Equal(("a", Given));
        (await _plugins.ContentOfAsync(KEY, Ct))!.Ledger.Version.Should().Be("1.0.0");

        // Nor does a reload put back what staff changed since.
        _notes.Put("a", "staff's");
        (await _plugins.ReloadAsync(KEY, Ct))!.Ok.Should().BeTrue();

        _notes.TextOf("a").Should().Be("staff's");
        _notes.Writes.Should().Be(1);
    }

    [Fact]
    public async Task Rolling_back_installs_the_earlier_versions_content()
    {
        await InstallAsync("1.0.0", Notes(("a", "one")));
        await InstallAsync("1.1.0", Notes(("a", "two"), ("b", "two")));

        var plan = (
            await _plugins.PlanRollbackAsync(
                KEY,
                "1.0.0",
                _ => null,
                new PluginContentOptions(STAFF),
                Ct
            )
        )!;

        plan.Ok.Should().BeTrue(plan.Message);
        Outcomes(plan).Should().Equal(("a", Updated));
        _notes.TextOf("a").Should().Be("two");

        var back = (
            await _plugins.RollbackAsync(
                KEY,
                "1.0.0",
                _ => null,
                new PluginContentOptions(STAFF),
                Ct
            )
        )!;

        back.Ok.Should().BeTrue(back.Message);
        Outcomes(back).Should().Equal(("a", Updated));

        // What the earlier version has not stays, as the hotel's to keep or remove.
        (_notes.TextOf("a"), _notes.TextOf("b")).Should().Be(("one", "two"));
        (await _plugins.ContentOfAsync(KEY, Ct))!.Ledger.Version.Should().Be("1.0.0");
    }

    [Fact]
    public async Task A_value_the_hotel_stores_its_own_way_is_not_taken_for_a_change_staff_made()
    {
        _notes.Stores = text => text.ToUpperInvariant();

        await InstallAsync("1.0.0", Notes(("a", "one")));
        _notes.TextOf("a").Should().Be("ONE");

        var update = await InstallAsync("1.1.0", Notes(("a", "two")));

        Outcomes(update).Should().Equal(("a", Updated));
        _notes.TextOf("a").Should().Be("TWO");
    }

    [Fact]
    public async Task A_section_that_fails_is_reported_and_the_others_are_installed()
    {
        _labels.Fails = new InvalidOperationException("The editor is down.");

        var result = await InstallAsync(
            "1.0.0",
            ("content/notes.json", Notes(("a", "one"))),
            ("content/labels.json", Notes(("x", "one"))),
            ("content/stickers.json", "[]"),
            // A folder is a section as a list is: one that is none is said, not passed over.
            ("content/pictures/picture.txt", "no section")
        );

        result.Ok.Should().BeTrue(result.Message);
        result
            .Content!.Sections.Select(x => (x.Section, x.Error))
            .Should()
            .Equal(
                ("notes", null),
                ("labels", "It could not be installed: The editor is down."),
                ("pictures", "This server has no content section called pictures."),
                ("stickers", "This server has no content section called stickers.")
            );
        _notes.TextOf("a").Should().Be("one");

        // The version is not recorded as in, so the panel still offers its content.
        (await _plugins.ContentOfAsync(KEY, Ct))!.Ledger.Version.Should().BeNull();

        _labels.Fails = null;

        var again = await RetryAsync();

        again.Content!.Sections[1].Items.Single().Outcome.Should().Be(Given);
        _labels.TextOf("x").Should().Be("one");
        (await _plugins.ContentOfAsync(KEY, Ct))!.Ledger.Version.Should().Be("1.0.0");
    }

    [Fact]
    public async Task Deleting_a_plugins_data_takes_back_only_the_rows_still_as_it_gave_them()
    {
        await GivenInstalledAndChangedAsync();

        var plan = (await _plugins.PlanUninstallAsync(KEY, Ct))!;

        plan.Data.Where(x => x.Kind == PluginDataKind.Content)
            .Select(x => (x.Name, x.Count, x.Detail))
            .Should()
            .Equal(("Notes", 1L, "Stay: 1 changed since, 1 the hotel had already, 1 in use."));
        _notes.Rows.Should().HaveCount(4, "the dry run removes nothing");

        var result = (
            await _plugins.UninstallAsync(KEY, PluginUninstallMode.DeleteData, STAFF, Ct)
        )!;

        result.Ok.Should().BeTrue(result.Message);
        result.Message.Should().Contain("1 row its content gave");

        // a goes; what staff changed, what the hotel had and what players hold stay.
        _notes
            .Rows.Values.Select(x => (x.Name, x.Text))
            .Should()
            .BeEquivalentTo([("b", "staff's"), ("same", "equal"), ("kept", "held by players")]);
        Ledger().Should().BeEmpty("the hotel forgets a plugin whose data is deleted");

        // Installed again, it is a plugin the hotel never had: what is there is the hotel's own.
        Outcomes(await InstallAsync("1.0.0", Pack()))
            .Should()
            .Equal(("a", Given), ("b", Kept), ("same", Adopted), ("kept", Adopted));
    }

    [Fact]
    public async Task What_a_newer_pack_no_longer_has_stays_unless_the_install_prunes_what_is_still_as_given()
    {
        _notes.Put("same", "equal");
        await InstallAsync(
            "1.0.0",
            Notes(
                ("a", "one"),
                ("b", "one"),
                ("c", "one"),
                ("same", "equal"),
                ("kept", "held by players"),
                ("gone", "one")
            )
        );
        _notes.Put("b", "staff's");
        _notes.Remove("gone");

        // A section's rows stay when their items leave the pack, and it says nothing of them.
        Outcomes(await InstallAsync("1.1.0", Notes(("a", "one"))))
            .Should()
            .Equal(("a", Unchanged));

        // One that prunes names them, and deletes none until it is asked to.
        _notes.Pruning = true;

        var named = await RetryAsync();

        Outcomes(named)
            .Should()
            .Equal(("a", Unchanged), ("b", Dropped), ("c", Dropped), ("kept", Dropped));
        named.Message.Should().EndWith("Its content: 3 no longer in the pack.");
        _notes.Rows.Should().HaveCount(5);

        // A pack with an item that can't be read may still have what the ledger knows.
        var unread = await InstallAsync(
            "1.2.0",
            new PluginContentOptions(STAFF) { Prune = true },
            ("content/notes.json", """[{ "name": "a", "text": "one" }, { "text": "nameless" }]""")
        );

        Outcomes(unread).Should().Equal(("a", Unchanged));
        _notes.Rows.Should().HaveCount(5);
        await InstallAsync("1.3.0", Notes(("a", "one")));

        var plan = (
            await _plugins.InstallContentAsync(
                KEY,
                _ => null,
                new PluginContentOptions(STAFF) { Prune = true },
                dryRun: true,
                Ct
            )
        )!;

        Outcomes(plan).Should().Equal(("a", Unchanged), ("b", Kept), ("c", Pruned), ("kept", Kept));
        _notes.Rows.Should().HaveCount(5, "the plan deletes nothing");

        var pruned = await RetryAsync(prune: true);

        // c goes; what staff changed and what players hold stay, and say why.
        Outcomes(pruned)
            .Should()
            .Equal(("a", Unchanged), ("b", Kept), ("c", Pruned), ("kept", Kept));
        pruned
            .Content!.Sections.Single()
            .Items.Select(x => x.Reason)
            .Should()
            .Equal(
                null,
                "The pack no longer has it, and staff changed it since the plugin gave it.",
                null,
                "The pack no longer has it. Players hold it."
            );
        pruned.Message.Should().EndWith("Its content: 2 kept as the hotel's, 1 deleted.");
        _notes.Rows.Values.Select(x => x.Name).Should().BeEquivalentTo("a", "b", "same", "kept");
        // What was deleted, here or by staff before, is forgotten; a row the hotel had is not the plugin's to delete.
        Ledger().Should().BeEquivalentTo("a", "b", "same", "kept", KEY);
    }

    [Fact]
    public async Task Keeping_a_plugins_data_keeps_its_rows_and_a_reinstall_picks_them_up()
    {
        await GivenInstalledAndChangedAsync();

        var result = (await _plugins.UninstallAsync(KEY, PluginUninstallMode.KeepData, STAFF, Ct))!;

        result.Ok.Should().BeTrue(result.Message);
        _notes.Rows.Should().HaveCount(4);

        Outcomes(await InstallAsync("1.0.0", Pack()))
            .Should()
            .Equal(("a", Unchanged), ("b", Kept), ("same", Unchanged), ("kept", Unchanged));
    }

    [Fact]
    public async Task A_plan_does_not_wait_for_what_an_earlier_section_of_the_plugin_brings()
    {
        // A label needs a note. The notes come first, and of the pack's two the hotel takes
        // the chair, so by the time the labels are written it has one.
        _notes.Writing = () =>
        {
            _labels.Has.Add("chair");

            return Task.CompletedTask;
        };

        var package = Package(
            "1.0.0",
            (
                "content/notes.json",
                """
                [
                  { "name": "chair", "text": "a seat" },
                  { "name": "sofa", "text": "refuse me" }
                ]
                """
            ),
            (
                "content/labels.json",
                """
                [
                  { "name": "on the chair", "text": "sit", "needs": "chair" },
                  { "name": "on the sofa", "text": "lie", "needs": "sofa" },
                  { "name": "on the table", "text": "eat", "needs": "table" }
                ]
                """
            )
        );

        await using var planned = new MemoryStream(package);
        var plan = await _plugins.PlanInstallAsync(
            planned,
            _ => null,
            new PluginContentOptions(STAFF),
            Ct
        );

        // The chair is on its way, so its label is given; the sofa is refused and nothing
        // brings a table, so theirs wait, each for what it lacks.
        Labels(plan)
            .Should()
            .Equal(
                ("on the chair", Given, ""),
                ("on the sofa", Waiting, "sofa"),
                ("on the table", Waiting, "table")
            );
        (_notes.Writes, _labels.Writes, _labels.Rows.Count).Should().Be((0, 0, 0));

        await using var installed = new MemoryStream(package);
        var install = await _plugins.InstallAsync(
            installed,
            _ => null,
            new PluginContentOptions(STAFF),
            Ct
        );

        Labels(install).Should().Equal(Labels(plan));
        _labels.TextOf("on the chair").Should().Be("sit");

        static (string Key, PluginContentOutcome Outcome, string Missing)[] Labels(
            PluginActionResult result
        ) =>
            [
                .. result
                    .Content!.Sections.Single(x => x.Section == "labels")
                    .Items.Select(x => (x.Key, x.Outcome, string.Join(", ", x.Missing))),
            ];
    }

    /// <summary>The pack installed over a hotel that had one of its notes, and one changed since.</summary>
    private async Task GivenInstalledAndChangedAsync()
    {
        _notes.Put("same", "equal");
        await InstallAsync("1.0.0", Pack());
        _notes.Put("b", "staff's");
    }

    private static string Pack() =>
        Notes(("a", "one"), ("b", "one"), ("same", "equal"), ("kept", "held by players"));

    private Task<PluginActionResult> InstallAsync(
        string version,
        string notes,
        bool overwrite = false
    ) => InstallAsync(version, overwrite, ("content/notes.json", notes));

    private Task<PluginActionResult> InstallAsync(
        string version,
        params (string Name, string Content)[] files
    ) => InstallAsync(version, false, files);

    private Task<PluginActionResult> InstallAsync(
        string version,
        bool overwrite,
        params (string Name, string Content)[] files
    ) => InstallAsync(version, new PluginContentOptions(STAFF, overwrite), files);

    private async Task<PluginActionResult> InstallAsync(
        string version,
        PluginContentOptions options,
        params (string Name, string Content)[] files
    )
    {
        await using var package = new MemoryStream(Package(version, files));
        var result = await _plugins.InstallAsync(package, _ => null, options, Ct);

        result.Ok.Should().BeTrue(result.Message);

        return result;
    }

    /// <summary>The content of the installed plugin, installed again from its folder.</summary>
    private async Task<PluginActionResult> RetryAsync(bool overwrite = false, bool prune = false)
    {
        var result = (
            await _plugins.InstallContentAsync(
                KEY,
                _ => null,
                new PluginContentOptions(STAFF, overwrite) { Prune = prune },
                dryRun: false,
                Ct
            )
        )!;

        result.Ok.Should().BeTrue(result.Message);

        return result;
    }

    private static (string Key, PluginContentOutcome Outcome)[] Outcomes(
        PluginActionResult result
    ) => Outcomes(result.Content!);

    private static (string Key, PluginContentOutcome Outcome)[] Outcomes(
        PluginContentReport report
    ) => [.. report.Sections.Single().Items.Select(x => (x.Key, x.Outcome))];

    /// <summary>Every item the ledger holds, of any plugin.</summary>
    private string[] Ledger()
    {
        using var db = _db.CreateDbContext();

        return
        [
            .. db.PluginContentItems.Select(x => x.ItemKey),
            .. db.PluginContent.Select(x => x.PluginKey),
        ];
    }

    private static string Notes(params (string Name, string Text)[] notes) =>
        JsonSerializer.Serialize(notes.Select(x => new { name = x.Name, text = x.Text }));

    private static byte[] Package(string version, params (string Name, string Content)[] files) =>
        PluginPackages.Zip(KEY, version, files);
}
