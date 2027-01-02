using System.Text;
using System.Text.Json;
using FluentAssertions;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Packs.Enums;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Primitives.Packs.Enums.PackOutcome;
using static Turbo.Tests.Support.PackHarness;

namespace Turbo.Tests.Packs;

/// <summary>
/// What a content pack becomes in the hotel (<c>docs/packs.md</c>), over the real installer, the
/// ledger in a relational database and a section of notes in memory: installing it, a newer
/// version of it or the same one again goes by one set of rules, a plan says what that would do
/// and changes nothing, and where people made the hotel differ the plan shows both and staff
/// choose.
/// </summary>
public sealed class PackInstallTests : IDisposable
{
    private readonly SqliteDb _db = new();
    private readonly PruningNotesContentSection _pages = new("pages", "Pages", 3);
    private readonly NotesContentSection _notes = new();
    private readonly NotesContentSection _labels = new("labels", "Labels", 2);
    private readonly PackHarness _packs;

    public PackInstallTests() => _packs = new PackHarness(_db, _labels, _pages, _notes);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _packs.Dispose();
        _db.Dispose();
    }

    [Fact]
    public async Task Installing_a_pack_gives_its_content_and_says_what_became_of_each_item()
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

        result
            .Message.Should()
            .Be(
                "Installed pack 1.0.0. 1 added, 1 adopted, 1 kept as the hotel's, 1 waiting, 1 refused, 3 unreadable."
            );
        result.Replaces.Should().BeNull();

        var section = result.Report!.Sections.Single();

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

        // The hotel remembers the pack, and each item of it.
        var pack = (await _packs.Packs.ListAsync(Ct)).Single();

        pack.Manifest.Should().Be(new PackManifest(KEY, KEY, "1.0.0", "Staff"));
        (pack.InstalledVersion, pack.HasFiles).Should().Be(("1.0.0", true));
        pack.Counts[PackItemState.Waiting].Should().Be(1);
        (await _packs.LedgerAsync())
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
    public async Task An_update_replaces_what_staff_changed_and_its_plan_shows_both_values_first()
    {
        await InstallAsync("1.0.0", Notes(("a", "one"), ("b", "one")));
        _notes.Put("b", "staff's");

        var update = Pack("1.1.0", Notes(("a", "two"), ("b", "two"), ("d", "two")));
        var plan = await _packs.PlanAsync(update);

        plan.Message.Should().Be("pack 1.1.0 can be installed over 1.0.0. 1 added, 2 updated.");
        Outcomes(plan).Should().Equal(("a", Updated), ("b", Updated), ("d", Given));
        Conflicts(plan)
            .Should()
            .Equal(
                (
                    "b",
                    PackConflict.StaffChanged,
                    """{"name":"b","text":"staff's"}""",
                    """{"name":"b","text":"two"}"""
                )
            );
        _notes.TextOf("b").Should().Be("staff's", "a plan writes nothing");

        Outcomes(await _packs.InstallAsync(update)).Should().Equal(Outcomes(plan));
        (_notes.TextOf("a"), _notes.TextOf("b"), _notes.TextOf("d"))
            .Should()
            .Be(("two", "two", "two"));

        // And b follows the pack again from there, with nothing to ask.
        var next = await InstallAsync("1.2.0", Notes(("b", "three")));

        Outcomes(next).Should().Equal(("b", Updated));
        Conflicts(next).Should().BeEmpty();
    }

    [Fact]
    public async Task A_change_staff_untick_stays_through_the_update_and_is_asked_again_by_the_next()
    {
        await InstallAsync("1.0.0", Notes(("a", "one"), ("b", "one")));
        _notes.Put("a", "staff's");
        _notes.Put("b", "staff's");

        var update = Pack("1.1.0", Notes(("a", "two"), ("b", "two")));
        var keep = Choose("notes", ("b", false));

        Outcomes(await _packs.PlanAsync(update, keep)).Should().Equal(("a", Updated), ("b", Kept));

        var result = await _packs.InstallAsync(update, keep);

        Outcomes(result).Should().Equal(("a", Updated), ("b", Kept));
        result
            .Report!.Sections[0]
            .Items[1]
            .Reason.Should()
            .Be("Staff changed it since the pack gave it.");
        (_notes.TextOf("a"), _notes.TextOf("b")).Should().Be(("two", "staff's"));

        // The choice was of that install: the next one is shown the difference again.
        var next = await _packs.PlanAsync(Pack("1.2.0", Notes(("a", "two"), ("b", "three"))));

        Outcomes(next).Should().Equal(("a", Unchanged), ("b", Updated));
        Conflicts(next).Select(x => x.Key).Should().Equal("b");
    }

    [Fact]
    public async Task What_staff_deleted_stays_deleted_unless_they_ask_for_it_back()
    {
        await InstallAsync("1.0.0", Notes(("a", "one"), ("c", "one")));
        _notes.Remove("c");

        var update = Pack("1.1.0", Notes(("a", "one"), ("c", "two")));
        var plan = await _packs.PlanAsync(update);

        Outcomes(plan).Should().Equal(("a", Unchanged), ("c", Removed));
        // There is no value of the hotel's to compare with.
        Conflicts(plan).Should().Equal(("c", PackConflict.StaffRemoved, null, null));

        Outcomes(await _packs.InstallAsync(update)).Should().Equal(Outcomes(plan));
        _notes.TextOf("c").Should().BeNull();

        // It is offered each time, and comes back as a row of the pack's.
        Outcomes(await _packs.InstallAgainAsync(Choose("notes", ("c", true))))
            .Should()
            .Equal(("a", Unchanged), ("c", Given));
        _notes.TextOf("c").Should().Be("two");
        Outcomes(await InstallAsync("1.2.0", Notes(("a", "one"), ("c", "three"))))
            .Should()
            .Equal(("a", Unchanged), ("c", Updated));
    }

    [Fact]
    public async Task The_hotels_own_row_is_replaced_only_when_staff_choose_it_and_follows_the_pack_from_then_on()
    {
        _notes.Put("own", "the hotel's");

        var pack = Pack("1.0.0", Notes(("own", "the pack's")));
        var plan = await _packs.PlanAsync(pack);

        Outcomes(plan).Should().Equal(("own", Kept));
        Conflicts(plan)
            .Should()
            .Equal(
                (
                    "own",
                    PackConflict.HotelsOwn,
                    """{"name":"own","text":"the hotel's"}""",
                    """{"name":"own","text":"the pack's"}"""
                )
            );

        await _packs.InstallAsync(pack);
        _notes.TextOf("own").Should().Be("the hotel's");

        Outcomes(await _packs.InstallAsync(pack, Choose("notes", ("own", true))))
            .Should()
            .Equal(("own", Updated));
        _notes.TextOf("own").Should().Be("the pack's");

        Outcomes(await InstallAsync("1.1.0", Notes(("own", "newer"))))
            .Should()
            .Equal(("own", Updated));
        _notes.TextOf("own").Should().Be("newer");
    }

    [Fact]
    public async Task A_pack_installed_twice_changes_nothing_and_a_newer_version_changes_what_it_changed()
    {
        var pack = Pack("1.0.0", Notes(("a", "one"), ("b", "one")));

        await _packs.InstallAsync(pack);

        var writes = _notes.Writes;
        var again = await _packs.InstallAsync(pack);

        Outcomes(again).Should().Equal(("a", Unchanged), ("b", Unchanged));
        again.Message.Should().Be("Installed pack 1.0.0. The hotel has it as it is.");
        again.Replaces.Should().Be("1.0.0");
        _notes.Writes.Should().Be(writes);

        var newer = await InstallAsync("2.0.0", Notes(("a", "one"), ("b", "two"), ("c", "two")));

        Outcomes(newer).Should().Equal(("a", Unchanged), ("b", Updated), ("c", Given));
        newer.Replaces.Should().Be("1.0.0");

        // One pack of that key, and its latest files only.
        var known = (await _packs.Packs.ListAsync(Ct)).Single();

        (known.Manifest.Version, known.InstalledVersion).Should().Be(("2.0.0", "2.0.0"));
        Directory.GetDirectories(_packs.Folder).Select(Path.GetFileName).Should().Equal(KEY);
        (await File.ReadAllTextAsync(Path.Combine(_packs.Folder, KEY, "content", "notes.json"), Ct))
            .Should()
            .Contain("\"c\"");
    }

    [Fact]
    public async Task A_file_a_newer_version_no_longer_has_is_not_left_among_the_packs_files()
    {
        await _packs.InstallAsync(
            Zip(
                KEY,
                "1.0.0",
                ("content/notes.json", Notes(("a", "one"))),
                ("content/labels.json", Notes(("x", "one")))
            )
        );
        await InstallAsync("1.1.0", Notes(("a", "one")));

        Directory
            .GetFiles(Path.Combine(_packs.Folder, KEY, "content"))
            .Select(Path.GetFileName)
            .Should()
            .Equal("notes.json");

        // What the section gave stays, as the hotel's.
        _labels.TextOf("x").Should().Be("one");
    }

    [Fact]
    public async Task An_item_waits_for_what_it_names_and_is_given_when_the_pack_is_installed_again()
    {
        var first = await InstallAsync(
            "1.0.0",
            """[{ "name": "later", "text": "waits", "needs": "chair" }]"""
        );

        Outcomes(first).Should().Equal(("later", Waiting));
        _notes.Rows.Should().BeEmpty();

        _notes.Has.Add("chair");

        Outcomes(await _packs.PlanAgainAsync()).Should().Equal(("later", Given));
        _notes.Rows.Should().BeEmpty("a plan writes nothing");

        Outcomes(await _packs.InstallAgainAsync()).Should().Equal(("later", Given));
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
        // A change staff made, which an install would replace. An arrival does not look at it.
        _notes.Put("a", "staff's");

        var writes = _notes.Writes;

        _notes.Has.Add("chair");
        await _packs.Installer.ArrivedAsync(["chair"], Ct);

        _notes.TextOf("later").Should().Be("waits");
        _notes.TextOf("other").Should().BeNull("it waits for something else");
        _notes.TextOf("a").Should().Be("staff's");
        _notes.Writes.Should().Be(writes + 1, "one batch, of the item that waited");
        (await _packs.LedgerAsync())
            .Should()
            .BeEquivalentTo([("a", Given), ("later", Given), ("other", Waiting)]);

        // Told of something nothing waits for, nothing is written.
        await _packs.Installer.ArrivedAsync(["lamp"], Ct);

        _notes.Writes.Should().Be(writes + 1);
    }

    // Nobody is there to be shown the difference, so it is left for the next install to ask.
    [Fact]
    public async Task An_item_given_as_what_it_waited_for_arrives_never_replaces_what_staff_changed()
    {
        await InstallAsync("1.0.0", Notes(("a", "one")));
        await InstallAsync("1.1.0", """[{ "name": "a", "text": "two", "needs": "chair" }]""");
        _notes.Put("a", "staff's");

        _notes.Has.Add("chair");
        await _packs.Installer.ArrivedAsync(["chair"], Ct);

        _notes.TextOf("a").Should().Be("staff's");

        Outcomes(await _packs.InstallAgainAsync()).Should().Equal(("a", Updated));
        _notes.TextOf("a").Should().Be("two");
    }

    [Fact]
    public async Task Without_its_files_a_pack_waits_and_says_to_upload_it_again()
    {
        var pack = Pack("1.0.0", """[{ "name": "later", "text": "waits", "needs": "chair" }]""");

        await _packs.InstallAsync(pack);
        Directory.Delete(Path.Combine(_packs.Folder, KEY), recursive: true);
        _notes.Has.Add("chair");

        await _packs.Installer.ArrivedAsync(["chair"], Ct);
        _notes.Rows.Should().BeEmpty();
        (await _packs.Packs.ListAsync(Ct)).Single().HasFiles.Should().BeFalse();

        var again = (
            await _packs.Packs.InstallAsync(KEY, _ => null, new PackInstallOptions(STAFF), Ct)
        )!;

        (again.Ok, again.Message)
            .Should()
            .Be((false, "The server has no files of pack any more: upload it again."));

        Outcomes(await _packs.InstallAsync(pack)).Should().Equal(("later", Given));
    }

    // A section's write may itself make what another item waits for, as a furniture write does.
    // Told of it inside an install, the retry is left to the install's end: starting inside it,
    // it would wait for the turn the install holds.
    [Fact]
    public async Task What_arrives_while_a_pack_is_being_installed_is_retried_once_the_install_ends()
    {
        string? duringTheInstall = "unset";

        _notes.Writing = async () =>
        {
            _notes.Writing = null;
            _notes.Has.Add("chair");
            await _packs.Installer.ArrivedAsync(["chair"], Ct);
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
        (await _packs.LedgerAsync()).Should().Equal(("a", Given), ("later", Given));
    }

    [Fact]
    public async Task What_is_installed_is_read_from_the_files_of_the_packs_that_gave_it()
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

        var revision = _packs.Installer.Revision;

        await _packs.InstallAgainAsync();
        _packs.Installer.Revision.Should().NotBe(revision);

        // What staff removed is not installed; what waits and what was adopted are.
        (await _packs.Installer.ItemsAsync("notes", Ct))
            .Select(x => x.Key)
            .Should()
            .Equal("own", "later");
        (await _packs.Installer.ItemsAsync("labels", Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_plan_says_what_the_install_does_and_keeps_and_changes_nothing()
    {
        _notes.Put("same", "equal");
        _notes.Put("own", "the hotel's");

        var package = Pack(
            "1.0.0",
            """
            [
              { "name": "new", "text": "added" },
              { "name": "same", "text": "equal" },
              { "name": "own", "text": "the pack's" },
              { "name": "later", "text": "waits", "needs": "chair" },
              { "name": "bad", "text": "refuse me" }
            ]
            """
        );
        PackContents? asked = null;

        using var stream = new MemoryStream(package);
        var plan = await _packs.Packs.PlanAsync(
            stream,
            x =>
            {
                asked = x;
                return null;
            },
            new PackInstallOptions(STAFF),
            Ct
        );

        plan.Ok.Should().BeTrue(plan.Message);
        plan.Message.Should().StartWith("pack 1.0.0 can be installed. 1 added");
        asked!.Sections.Should().Equal("notes");

        _notes.Rows.Should().HaveCount(2);
        _notes.Writes.Should().Be(0);
        Directory.Exists(_packs.Folder).Should().BeFalse();
        (await _packs.Packs.ListAsync(Ct)).Should().BeEmpty();
        Ledger().Should().BeEmpty();

        var install = await _packs.InstallAsync(package);

        Outcomes(install).Should().Equal(Outcomes(plan));
        install.Report!.Summary().Should().Be(plan.Report!.Summary());
    }

    [Fact]
    public async Task A_pack_the_caller_may_not_install_leaves_nothing_behind()
    {
        using var stream = new MemoryStream(Pack("1.0.0", Notes(("a", "one"))));
        var result = await _packs.Packs.InstallAsync(
            stream,
            x => $"Not {x.Manifest.Name}.",
            new PackInstallOptions(STAFF),
            Ct
        );

        (result.Ok, result.Message, result.Report).Should().Be((false, "Not pack.", null));
        _notes.Rows.Should().BeEmpty();
        Directory.Exists(_packs.Folder).Should().BeFalse();
        (await _packs.Packs.ListAsync(Ct)).Should().BeEmpty();
    }

    public static TheoryData<string, string, string> NoPacks =>
        new()
        {
            {
                "manifest.json",
                """{ "Key": "x" }""",
                "This is a plugin, not a content pack: install it on the Plugins page."
            },
            { "readme.txt", "hello", "The package has no pack.json at its root." },
            { "pack.json", "{ oops", "pack.json can't be read: *" },
            { "pack.json", """{ "name": "A", "version": "1" }""", "The pack has no key." },
            {
                "pack.json",
                """{ "key": "../up", "name": "A", "version": "1" }""",
                "The pack's key \"../up\" can only have lowercase letters, digits, '-' and '_', and up to 64 of them."
            },
            { "pack.json", """{ "key": "a", "name": "A" }""", "The pack has no version." },
            {
                "pack.json",
                """{ "key": "a", "name": "A", "version": "1" }""",
                "A has nothing in its content folder."
            },
        };

    [Theory]
    [MemberData(nameof(NoPacks))]
    public async Task A_package_that_is_no_pack_is_refused_with_what_it_is(
        string file,
        string content,
        string why
    )
    {
        using var stream = new MemoryStream(ZipOf((file, Encoding.UTF8.GetBytes(content))));
        var result = await _packs.Packs.InstallAsync(
            stream,
            _ => null,
            new PackInstallOptions(STAFF),
            Ct
        );

        result.Ok.Should().BeFalse();
        result.Message.Should().Match(why);
        Directory.Exists(_packs.Folder).Should().BeFalse();
    }

    [Fact]
    public async Task A_pack_larger_than_the_server_takes_or_with_a_file_outside_it_is_refused()
    {
        using var small = new PackHarness(_db, _ => { }, maxUploadBytes: 1024);
        using var large = new MemoryStream(
            Zip(KEY, "1.0.0", ("content/notes.json", new string(' ', 4096)))
        );

        (await small.Packs.PlanAsync(large, _ => null, new PackInstallOptions(STAFF), Ct))
            .Message.Should()
            .StartWith("The package unpacks to more than");

        using var climbing = new MemoryStream(Zip(KEY, "1.0.0", ("../outside.txt", "x")));

        (await _packs.Packs.PlanAsync(climbing, _ => null, new PackInstallOptions(STAFF), Ct))
            .Message.Should()
            .Be("The package has a file outside its folder: ../outside.txt.");
    }

    [Fact]
    public async Task A_pack_zipped_with_its_folder_around_it_is_read_from_that_folder()
    {
        using var zip = new MemoryStream(
            ZipOf(
                (
                    "my-pack/pack.json",
                    """{ "key": "mine", "name": "Mine", "version": "3", "author": "Me" }"""u8.ToArray()
                ),
                ("my-pack/content/notes.json", Encoding.UTF8.GetBytes(Notes(("a", "one"))))
            )
        );
        var result = await _packs.Packs.InstallAsync(
            zip,
            _ => null,
            new PackInstallOptions(STAFF),
            Ct
        );

        result.Pack.Should().Be(new PackManifest("mine", "Mine", "3", "Me"));
        Outcomes(result).Should().Equal(("a", Given));
    }

    [Fact]
    public async Task A_value_the_hotel_stores_its_own_way_is_not_taken_for_a_change_staff_made()
    {
        _notes.Stores = text => text.ToUpperInvariant();

        await InstallAsync("1.0.0", Notes(("a", "one")));
        _notes.TextOf("a").Should().Be("ONE");

        var update = await InstallAsync("1.1.0", Notes(("a", "two")));

        Outcomes(update).Should().Equal(("a", Updated));
        Conflicts(update).Should().BeEmpty();
        _notes.TextOf("a").Should().Be("TWO");
    }

    [Fact]
    public async Task A_section_that_fails_is_reported_and_the_others_are_installed()
    {
        _labels.Fails = new InvalidOperationException("The editor is down.");

        var result = await _packs.InstallAsync(
            Zip(
                KEY,
                "1.0.0",
                ("content/notes.json", Notes(("a", "one"))),
                ("content/labels.json", Notes(("x", "one"))),
                ("content/stickers.json", "[]"),
                // A folder is a section as a list is: one that is none is said, not passed over.
                ("content/pictures/picture.txt", "no section")
            )
        );

        result
            .Report!.Sections.Select(x => (x.Section, x.Error))
            .Should()
            .Equal(
                ("notes", null),
                ("labels", "It could not be installed: The editor is down."),
                ("pictures", "This server has no content section called pictures."),
                ("stickers", "This server has no content section called stickers.")
            );
        _notes.TextOf("a").Should().Be("one");

        // The version is not recorded as in, so the panel still offers the rest.
        (await _packs.Packs.ListAsync(Ct)).Single().InstalledVersion.Should().BeNull();

        _labels.Fails = null;

        var again = await _packs.InstallAgainAsync();

        again.Report!.Sections[1].Items.Single().Outcome.Should().Be(Given);
        _labels.TextOf("x").Should().Be("one");
        (await _packs.Packs.ListAsync(Ct)).Single().InstalledVersion.Should().Be("1.0.0");
    }

    [Fact]
    public async Task What_a_newer_pack_no_longer_has_stays_unless_the_install_prunes_what_is_still_as_given()
    {
        _pages.Put("same", "equal");
        await PagesAsync(
            "1.0.0",
            ("a", "one"),
            ("b", "one"),
            ("c", "one"),
            ("same", "equal"),
            ("kept", "held by players"),
            ("gone", "one")
        );
        await InstallAsync("1.0.0", Notes(("n", "one")), "notes-pack");
        _pages.Put("b", "staff's");
        _pages.Remove("gone");

        // A section that prunes names what its pack no longer has, and deletes none until asked.
        var named = await PagesAsync("1.1.0", ("a", "one"));

        Outcomes(named)
            .Should()
            .Equal(("a", Unchanged), ("b", Dropped), ("c", Dropped), ("kept", Dropped));
        named.Message.Should().Be("Installed pack 1.1.0. 3 no longer in the pack.");
        _pages.Rows.Should().HaveCount(5);

        // The rows of any other section stay when their items leave the pack, and it says nothing.
        Outcomes(
                await InstallAsync(
                    "1.1.0",
                    Notes(("m", "one")),
                    "notes-pack",
                    new PackInstallOptions(STAFF) { Prune = true }
                )
            )
            .Should()
            .Equal(("m", Given));
        _notes.TextOf("n").Should().Be("one");

        var prune = new PackInstallOptions(STAFF) { Prune = true };

        // A pack with an item that can't be read may still have what the ledger knows.
        var unread = await _packs.InstallAsync(
            Zip(
                KEY,
                "1.2.0",
                (
                    "content/pages.json",
                    """[{ "name": "a", "text": "one" }, { "text": "nameless" }]"""
                )
            ),
            prune
        );

        Outcomes(unread).Should().Equal(("a", Unchanged));
        _pages.Rows.Should().HaveCount(5);
        await PagesAsync("1.3.0", ("a", "one"));

        Outcomes(await _packs.PlanAgainAsync(prune))
            .Should()
            .Equal(("a", Unchanged), ("b", Kept), ("c", Pruned), ("kept", Kept));
        _pages.Rows.Should().HaveCount(5, "the plan deletes nothing");

        var pruned = await _packs.InstallAgainAsync(prune);

        // c goes; what staff changed and what players hold stay, and say why.
        Outcomes(pruned)
            .Should()
            .Equal(("a", Unchanged), ("b", Kept), ("c", Pruned), ("kept", Kept));
        pruned
            .Report!.Sections.Single()
            .Items.Select(x => x.Reason)
            .Should()
            .Equal(
                null,
                "The pack no longer has it, and staff changed it since the pack gave it.",
                null,
                "The pack no longer has it. Players hold it."
            );
        pruned.Message.Should().EndWith("2 kept as the hotel's, 1 deleted.");
        _pages.Rows.Values.Select(x => x.Name).Should().BeEquivalentTo("a", "b", "same", "kept");
        // What was deleted, here or by staff before, is forgotten; a row the hotel had is not the
        // pack's to delete.
        (await _packs.LedgerAsync())
            .Select(x => x.Key)
            .Should()
            .BeEquivalentTo("a", "b", "same", "kept");
    }

    [Fact]
    public async Task A_plan_does_not_wait_for_what_an_earlier_section_of_the_pack_brings()
    {
        // A label needs a note. The notes come first, and of the pack's two the hotel takes
        // the chair, so by the time the labels are written it has one.
        _notes.Writing = () =>
        {
            _labels.Has.Add("chair");

            return Task.CompletedTask;
        };

        var package = Zip(
            KEY,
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
        var plan = await _packs.PlanAsync(package);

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

        var install = await _packs.InstallAsync(package);

        Labels(install).Should().Equal(Labels(plan));
        _labels.TextOf("on the chair").Should().Be("sit");

        static (string Key, PackOutcome Outcome, string Missing)[] Labels(PackResult result) =>
            [
                .. result
                    .Report!.Sections.Single(x => x.Section == "labels")
                    .Items.Select(x => (x.Key, x.Outcome, string.Join(", ", x.Missing))),
            ];
    }

    [Fact]
    public async Task A_pack_made_of_the_hotels_rows_installs_on_another_hotel()
    {
        _notes.Put("a", "one");
        _notes.Put("b", "one");
        _labels.Put("x", "one");

        var zip = await _packs.Packs.MakeAsync(
            PackManifest.Create("mine", "Mine", "1.0.0", null),
            await _packs.Packs.DraftAsync(
                [new ContentSelection("notes", ["b"]), new ContentSelection("labels", null)],
                Ct
            ),
            Ct
        );

        using var db = new SqliteDb();
        var notes = new NotesContentSection();
        var labels = new NotesContentSection("labels", "Labels", 2);
        using var other = new PackHarness(db, notes, labels);

        (await other.InstallAsync(zip))
            .Pack.Should()
            .Be(new PackManifest("mine", "Mine", "1.0.0", ""));
        notes.Rows.Values.Select(x => x.Name).Should().Equal("b");
        labels.TextOf("x").Should().Be("one");

        await _packs
            .Packs.Invoking(x =>
                x.MakeAsync(
                    PackManifest.Create("mine", "Mine", "1", null),
                    new PackDraft([], []),
                    Ct
                )
            )
            .Should()
            .ThrowAsync<ArgumentException>()
            .WithMessage("Choose what of the hotel the pack holds.");
        await _packs
            .Packs.Invoking(x => x.DraftAsync([new ContentSelection("notes", ["nope"])], Ct))
            .Should()
            .ThrowAsync<ArgumentException>()
            .WithMessage("Notes: the hotel has no nope.");
    }

    private Task<PackResult> InstallAsync(
        string version,
        string notes,
        string key = KEY,
        PackInstallOptions? options = null
    ) => _packs.InstallAsync(Zip(key, version, ("content/notes.json", notes)), options);

    private Task<PackResult> PagesAsync(
        string version,
        params (string Name, string Text)[] pages
    ) => _packs.InstallAsync(Zip(KEY, version, ("content/pages.json", Notes(pages))));

    private static byte[] Pack(string version, string notes) =>
        Zip(KEY, version, ("content/notes.json", notes));

    /// <summary>What the report leaves staff to choose: each item, why, the hotel's value and the pack's.</summary>
    private static (string Key, PackConflict Why, string? Hotel, string? Pack)[] Conflicts(
        PackResult result
    ) =>
        [
            .. result
                .Report!.Sections.Single()
                .Items.Where(x => x.Conflict is not null)
                .Select(x => (x.Key, x.Conflict!.Value, x.HotelValue, x.PackValue)),
        ];

    /// <summary>Every item the ledger holds, of any pack.</summary>
    private string[] Ledger()
    {
        using var db = _db.CreateDbContext();

        return [.. db.ContentPackItems.Select(x => x.ItemKey)];
    }

    private static string Notes(params (string Name, string Text)[] notes) =>
        JsonSerializer.Serialize(notes.Select(x => new { name = x.Name, text = x.Text }));
}
