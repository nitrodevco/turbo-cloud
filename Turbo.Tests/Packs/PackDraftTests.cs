using FluentAssertions;
using Turbo.Packs.Installing;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Wallet;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Packs;

/// <summary>
/// What a new pack holds beside the rows staff chose (<see cref="PackDrafter"/>,
/// <c>docs/packs.md</c>): what those use of the hotel's own, and what that uses. What each
/// kind of row uses is its section's to say, and is tested with it.
/// </summary>
public sealed class PackDraftTests : IDisposable
{
    private readonly SqliteDb _db = new();

    // Notes need labels, and labels notes.
    private readonly NotesContentSection _notes = new() { NeedsOf = "labels" };
    private readonly NotesContentSection _labels = new("labels", "Labels", 2) { NeedsOf = "notes" };
    private readonly PackHarness _packs;

    public PackDraftTests() => _packs = new PackHarness(_db, _labels, _notes);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _packs.Dispose();
        _db.Dispose();
    }

    [Fact]
    public async Task A_row_brings_what_it_uses_and_what_that_uses_and_says_what_each_is_for()
    {
        _notes.Put("chair", "A chair", needs: "cushion");
        _notes.Put("feather", "A feather", needs: "cushion");
        _notes.Put("alone", "Alone");
        // The name a row uses may be in another case than the row's own.
        _labels.Put("Cushion", "A cushion", needs: "feather");
        _labels.Put("unused", "Unused");

        var draft = await DraftAsync(new ContentSelection("notes", ["chair"]));

        Rows(draft)
            .Should()
            .Equal(
                ("notes", "chair", null),
                ("notes", "feather", "A cushion"),
                ("labels", "Cushion", "A chair")
            );
        draft.Named.Should().BeEmpty();
    }

    [Fact]
    public async Task What_every_hotel_has_is_named_and_comes_along_only_when_staff_choose_it()
    {
        _notes.Put("chair", "A chair", needs: "habbo");
        _notes.Put("table", "A table", needs: "gone");
        _labels.Put("habbo", "Habbo's");
        _labels.EveryHotels.Add("habbo");

        var draft = await DraftAsync(new ContentSelection("notes", null));

        Rows(draft).Should().Equal(("notes", "chair", null), ("notes", "table", null));
        draft.Named.Should().Equal("note gone", "note habbo");

        var chosen = await DraftAsync(
            new ContentSelection("labels", ["habbo"]),
            new ContentSelection("notes", ["chair"])
        );

        Rows(chosen).Should().Equal(("notes", "chair", null), ("labels", "habbo", null));
        chosen.Named.Should().BeEmpty();
    }

    [Fact]
    public async Task A_pack_made_of_one_row_installs_whole_on_a_hotel_that_has_none_of_it()
    {
        _notes.Put("chair", "A chair", needs: "cushion");
        _labels.Put("cushion", "A cushion");

        var zip = await _packs.Packs.MakeAsync(
            PackManifest.Create("mine", "Mine", "1.0.0", null),
            await DraftAsync(new ContentSelection("notes", ["chair"])),
            Ct
        );

        using var db = new SqliteDb();
        var notes = new NotesContentSection();
        var labels = new NotesContentSection("labels", "Labels", 2);
        using var other = new PackHarness(db, notes, labels);

        notes.Has.Add("cushion");
        await other.InstallAsync(zip);

        notes.TextOf("chair").Should().Be("A chair");
        labels.TextOf("cushion").Should().Be("A cushion");
    }

    [Fact]
    public async Task What_can_not_be_chosen_is_refused_with_why()
    {
        _notes.Put("chair", "A chair");

        (await RefusedAsync(new ContentSelection("stickers", null)))
            .Should()
            .Be("There is no content section called stickers.");
        (
            await RefusedAsync(
                new ContentSelection("notes", ["chair"]),
                new ContentSelection("notes", null)
            )
        )
            .Should()
            .Be("Notes are chosen twice.");
    }

    /// <summary>
    /// A pack never says it lacks the currencies every hotel has, so what the code counts as those
    /// must be what a new hotel starts with.
    /// </summary>
    [Fact]
    public async Task The_currencies_every_hotel_has_are_those_a_new_one_starts_with()
    {
        await SqlFiles.RunAsync(_db, "fresh-start/currencies.sql", Ct);

        await using var db = await _db.CreateDbContextAsync(Ct);

        db.CurrencyTypes.AsEnumerable()
            .Select(x =>
                CurrencyKeys.KeyOf(
                    new CurrencyKind
                    {
                        CurrencyType = x.CurrencyType,
                        ActivityPointType = x.ActivityPointType,
                    }
                )
            )
            .Should()
            .BeEquivalentTo(CurrencyKeys.EVERY_HOTELS);
    }

    private Task<PackDraft> DraftAsync(params ContentSelection[] selections) =>
        _packs.Packs.DraftAsync([.. selections], Ct);

    private async Task<string> RefusedAsync(params ContentSelection[] selections) =>
        (
            await this.Invoking(x => x.DraftAsync(selections))
                .Should()
                .ThrowAsync<ArgumentException>()
        )
            .Which
            .Message;

    private static (string Section, string Key, string? For)[] Rows(PackDraft draft) =>
        [
            .. draft.Sections.SelectMany(x =>
                x.Rows.Select(row => (x.Section.Name, row.Row.Key, row.For))
            ),
        ];
}
