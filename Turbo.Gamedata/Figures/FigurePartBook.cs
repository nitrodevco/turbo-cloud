using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Database.Entities.Gamedata;
using Turbo.Primitives.Gamedata;

namespace Turbo.Gamedata.Figures;

/// <summary>
/// The clothing parts' numbers (<c>figure_parts</c>) for one unit of work: which row a number
/// means to who names it, and the number a part new to the hotel gets.
/// <list type="bullet">
/// <item>Habbo's parts keep Habbo's number while that is there for the taking: no part has it, or
/// one that nothing draws and Habbo doesn't name.</item>
/// <item>A part of a library of the hotel's own gets a number of the hotel's own range
/// (<see cref="CustomNumbers.CLOTHING_PARTS"/>), so a later release of Habbo's finds its numbers
/// free. It keeps the one its file has when that is a free one of the range, or the number of a
/// part a piece of the hotel's own named before any library drew it.</item>
/// <item>Habbo's parts are found by Habbo's number, whatever number the hotel gave them; a
/// library's by the number its file had when it was taken in.</item>
/// <item>A part that can't keep its number gets the next of that range no part has, and the
/// library it came in is renamed to it as it is kept (<see cref="KeepUpload"/>). The parts of one number that arrive together
/// move together: the client draws a left sleeve from the right one's pictures of the same
/// number. That next number is none arriving with it (<see cref="Expect"/>): a part that moved
/// onto its neighbour's would move the neighbour, and so on down the file.</item>
/// <item>A part has at most one library. The first to draw it keeps it; Habbo ships a few parts
/// in two libraries, and the second is not listed for them.</item>
/// </list>
/// A row's number never changes once given, and a library taken away keeps its rows, so the same
/// file uploaded again gets the same numbers. What the book makes or changes is saved by whoever
/// saves the context.
/// </summary>
internal sealed class FigurePartBook
{
    private readonly TurboDbContext? _dbCtx;
    private readonly Dictionary<(string Type, int Number), FigurePartEntity> _byNumber = [];
    private readonly Dictionary<(string Type, int HabboId), FigurePartEntity> _byHabbo = [];
    private readonly Dictionary<
        (string Library, string Type, int FileId),
        FigurePartEntity
    > _byFile = [];
    private readonly Dictionary<int, HashSet<int>> _habboNumbers = [];
    private readonly Dictionary<string, HashSet<FigurePartEntity>> _byLibrary = new(
        StringComparer.OrdinalIgnoreCase
    );
    private readonly RowNumbers _numbers;

    private FigurePartBook(TurboDbContext? dbCtx, IEnumerable<int> given)
    {
        _dbCtx = dbCtx;
        _numbers = new RowNumbers(CustomNumbers.CLOTHING_PARTS, given);
    }

    /// <summary>
    /// The hotel's number for each of Habbo's parts of one type that has another than Habbo's:
    /// what a file of Habbo's that names such a part by number is read through.
    /// </summary>
    public static async Task<Dictionary<int, int>> MovedAsync(
        TurboDbContext dbCtx,
        string type,
        CancellationToken ct
    )
    {
        var rows = await dbCtx
            .FigureParts.AsNoTracking()
            .Where(x => x.Type == type && x.HabboId != null && x.HabboId != x.Number)
            .OrderBy(x => x.Number)
            .Select(x => new { HabboId = x.HabboId!.Value, x.Number })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var moved = new Dictionary<int, int>();

        foreach (var row in rows)
            moved.TryAdd(row.HabboId, row.Number);

        return moved;
    }

    /// <summary>
    /// The book over every part, or - for one library's worth - over the rows its numbers could
    /// meet: each with one of <paramref name="numbers"/> as its own or as Habbo's, and every row
    /// of <paramref name="library"/>.
    /// </summary>
    /// <param name="tracked">Whether what the book makes and changes is to be saved with the context; false to only work it out.</param>
    public static async Task<FigurePartBook> LoadAsync(
        TurboDbContext dbCtx,
        bool tracked,
        CancellationToken ct,
        IReadOnlyCollection<int>? numbers = null,
        string? library = null
    )
    {
        var query = tracked ? dbCtx.FigureParts.AsQueryable() : dbCtx.FigureParts.AsNoTracking();

        if (numbers is not null)
            query = query.Where(x =>
                numbers.Contains(x.Number)
                || (x.HabboId != null && numbers.Contains(x.HabboId.Value))
                || (library != null && x.Library == library)
            );

        var rows = await query.ToListAsync(ct).ConfigureAwait(false);

        // A part that moved has a number none of these is; whatever else has that number is
        // needed to see that it is taken.
        if (numbers is not null)
        {
            var known = rows.Select(x => x.Id).ToHashSet();
            var others = rows.Select(x => x.Number)
                .Where(x => !numbers.Contains(x))
                .Distinct()
                .ToList();

            if (others.Count > 0)
                rows.AddRange(
                    await (tracked ? dbCtx.FigureParts : dbCtx.FigureParts.AsNoTracking())
                        .Where(x => others.Contains(x.Number) && !known.Contains(x.Id))
                        .ToListAsync(ct)
                        .ConfigureAwait(false)
                );
        }

        var given = await dbCtx
            .FigureParts.AsNoTracking()
            .Where(x =>
                x.Number >= CustomNumbers.CLOTHING_PARTS.First
                && x.Number <= CustomNumbers.CLOTHING_PARTS.Last
            )
            .Select(x => x.Number)
            .Distinct()
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var book = new FigurePartBook(tracked ? dbCtx : null, given);

        foreach (var row in rows)
            book.Index(row);

        return book;
    }

    /// <summary>
    /// The numbers that are about to be asked for, which a part that has to move then stays
    /// clear of. Each call below expects its own; whoever asks for a whole file's parts over
    /// several calls (a release's pieces, a figure map's libraries) says them all first.
    /// </summary>
    public void Expect(IEnumerable<int> numbers) => _numbers.SetAside(numbers);

    /// <summary>Whether Habbo lists the library: one of its parts is Habbo's.</summary>
    public bool IsHabbo(string library) =>
        _byLibrary.TryGetValue(library, out var rows) && rows.Any(x => x.HabboId is not null);

    /// <summary>The parts Habbo's figure data or figure map calls these, in their order, found or made.</summary>
    public List<FigurePartEntity> Habbo(IReadOnlyList<(string Type, int Number)> parts)
    {
        Expect(parts.Select(x => x.Number));

        var found = new Dictionary<(string, int), FigurePartEntity>();

        foreach (var group in parts.Distinct().GroupBy(x => x.Number))
        {
            var unknown = new List<string>();

            foreach (var part in group)
            {
                if (_byHabbo.TryGetValue(part, out var known))
                    found[part] = known;
                else
                    unknown.Add(part.Type);
            }

            if (unknown.Count == 0)
                continue;

            var rows = Settle(
                group.Key,
                unknown,
                _habboNumbers.GetValueOrDefault(group.Key) ?? [],
                own: false
            );

            foreach (var row in rows)
            {
                row.HabboId = group.Key;
                Touch(row);
                Index(row);
                found[(row.Type, group.Key)] = row;
            }
        }

        return [.. parts.Select(x => found[x])];
    }

    /// <summary>The part a piece of the hotel's own calls this: the row of that number, found or made.</summary>
    public FigurePartEntity Named(string type, int number) =>
        _byNumber.TryGetValue((type, number), out var row)
            ? row
            : Add(new FigurePartEntity { Type = type, Number = number });

    /// <summary>
    /// What Habbo's figure map lists under a library, and nothing else of that library's: each
    /// part is drawn by it, unless another library drew it first, which keeps it.
    /// </summary>
    public void ListHabbo(string library, IReadOnlyList<(string Type, int Number)> parts)
    {
        var listed = new HashSet<FigurePartEntity>();

        foreach (var row in Habbo(parts))
        {
            if (row.Library is null)
                Draw(row, library, row.HabboId);

            if (SameLibrary(row.Library, library))
                listed.Add(row);
        }

        List(library, listed);
    }

    /// <summary>
    /// A library of Habbo's kept as Habbo ships it, so its file's numbers are Habbo's: every part
    /// it holds is drawn by it, unless another library drew that part first. Which of them the
    /// figure map lists is Habbo's map's to say (<see cref="ListHabbo"/>). The parts whose number
    /// here is not the file's, each by the type and number the file has: what to rename in it.
    /// </summary>
    public Dictionary<(string Type, int Number), int> KeepHabbo(
        string library,
        IReadOnlyList<(string Type, int Number)> parts
    )
    {
        var held = parts.Distinct().ToList();
        var moved = new Dictionary<(string, int), int>();

        foreach (var (part, row) in held.Zip(Habbo(held)))
        {
            if (row.Library is null)
                Draw(row, library, part.Number);

            if (row.Number != part.Number)
                moved[part] = row.Number;
        }

        return moved;
    }

    /// <summary>
    /// An uploaded library's file kept: every part it holds is drawn by it, unless another
    /// library drew that part first. One of the hotel's own lists every part it holds, and its
    /// parts get numbers of the hotel's own range; one uploaded under the name of a library Habbo lists is that
    /// library replaced, and its numbers are read as Habbo's. The parts whose number here is not
    /// the file's, each by the type and number the file has: what to rename in it.
    /// </summary>
    /// <param name="move">
    /// Whether a part can get another number than its file's. False for a file the hotel already had,
    /// which can't be renamed now: it draws every part of its that no library does, and a part
    /// another library draws is left to that one.
    /// </param>
    public Dictionary<(string Type, int Number), int> KeepUpload(
        string library,
        IReadOnlyList<(string Type, int Number)> parts,
        bool move = true
    )
    {
        Expect(parts.Select(x => x.Number));

        var habbo = IsHabbo(library);
        var mine = new HashSet<FigurePartEntity>();
        var moved = new Dictionary<(string, int), int>();
        var rest = new List<(string Type, int Number)>();

        foreach (var part in parts.Distinct())
        {
            // The file has the numbers the hotel gave this library, or those it first came with.
            if (
                (_byNumber.TryGetValue(part, out var row) && SameLibrary(row.Library, library))
                || _byFile.TryGetValue((Fold(library), part.Type, part.Number), out row)
            )
                Kept(part, row);
            else
                rest.Add(part);
        }

        if (habbo && move)
        {
            foreach (var (part, row) in rest.Zip(Habbo(rest)))
            {
                if (row.Library is null)
                    Draw(row, library, part.Number);

                Kept(part, row);
            }

            return moved;
        }

        foreach (var group in rest.GroupBy(x => x.Number))
        {
            var types = group.Select(x => x.Type).ToList();
            var rows = move
                ? Settle(group.Key, types, NumbersOf(library, group.Key), own: true)
                : [.. types.Select(type => Named(type, group.Key)).Where(x => x.Library is null)];

            foreach (var row in rows)
            {
                Draw(row, library, group.Key);
                Kept((row.Type, group.Key), row);
            }
        }

        if (!habbo)
            List(library, mine);

        return moved;

        void Kept((string Type, int Number) part, FigurePartEntity row)
        {
            if (row.Number != part.Number)
                moved[part] = row.Number;

            if (SameLibrary(row.Library, library))
                mine.Add(row);
        }
    }

    /// <summary>
    /// The rows these types of one number get together: those of the number they came with, or of
    /// one their siblings have, when each is there for the taking; else of the next number no
    /// part has.
    /// </summary>
    /// <param name="own">
    /// Whether they are the hotel's own, which keep the number they came with only when it is one
    /// of the hotel's range, or when a piece named a part by it already.
    /// </param>
    private List<FigurePartEntity> Settle(
        int wanted,
        List<string> types,
        IEnumerable<int> siblings,
        bool own
    )
    {
        int? free = null;
        var keeps =
            !own
            || CustomNumbers.CLOTHING_PARTS.Contains(wanted)
            || types.Exists(type => _byNumber.ContainsKey((type, wanted)));

        foreach (var number in keeps ? siblings.Append(wanted) : siblings)
        {
            if (!types.TrueForAll(type => Open((type, number))))
                continue;

            free = number;

            break;
        }

        var chosen = free ?? _numbers.TakeNext();

        return [.. types.Select(type => Named(type, chosen))];
    }

    /// <summary>Whether the number is there for the taking: no part has it, or one that nothing draws and Habbo doesn't name.</summary>
    private bool Open((string Type, int Number) part) =>
        !_byNumber.TryGetValue(part, out var row) || row is { Library: null, HabboId: null };

    /// <summary>The numbers a library's parts of one file number were given before.</summary>
    private List<int> NumbersOf(string library, int fileId) =>
        _byLibrary.TryGetValue(library, out var rows)
            ? [.. rows.Where(x => x.FileId == fileId).Select(x => x.Number).Distinct()]
            : [];

    private void Draw(FigurePartEntity row, string library, int? fileId)
    {
        row.Library = library;
        row.FileId = fileId;
        Touch(row);
        Index(row);
    }

    /// <summary>The library's parts the figure map lists made these, and no others.</summary>
    private void List(string library, HashSet<FigurePartEntity> listed)
    {
        foreach (var row in _byLibrary.GetValueOrDefault(library) ?? [])
        {
            if (row.Listed == listed.Contains(row))
                continue;

            row.Listed = !row.Listed;
            Touch(row);
        }
    }

    private FigurePartEntity Add(FigurePartEntity row)
    {
        _dbCtx?.FigureParts.Add(row);
        _numbers.Occupy(row.Number);
        Index(row);

        return row;
    }

    private void Index(FigurePartEntity row)
    {
        _byNumber[(row.Type, row.Number)] = row;

        if (row.HabboId is { } habbo)
        {
            _byHabbo.TryAdd((row.Type, habbo), row);

            if (!_habboNumbers.TryGetValue(habbo, out var numbers))
                _habboNumbers[habbo] = numbers = [];

            numbers.Add(row.Number);
        }

        if (row.Library is not { } library)
            return;

        if (row.FileId is { } file)
            _byFile.TryAdd((Fold(library), row.Type, file), row);

        if (!_byLibrary.TryGetValue(library, out var rows))
            _byLibrary[library] = rows = [];

        rows.Add(row);
    }

    /// <summary>A row the book changed is saved even while the context is not looking for changes.</summary>
    private void Touch(FigurePartEntity row)
    {
        if (_dbCtx?.Entry(row) is { State: EntityState.Unchanged } entry)
            entry.State = EntityState.Modified;
    }

    /// <summary>A bundle's name is one whatever its case, as its row's is.</summary>
    private static string Fold(string library) => library.ToUpperInvariant();

    private static bool SameLibrary(string? one, string other) =>
        string.Equals(one, other, StringComparison.OrdinalIgnoreCase);
}
