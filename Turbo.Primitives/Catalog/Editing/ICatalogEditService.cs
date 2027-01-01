using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Catalog.Editing;

/// <summary>
/// Changing the catalog: its pages and offers, saved to the database as each edit is made, and
/// put in front of players by <see cref="PublishAsync"/>, which reloads the catalogs and tells
/// every client online to refresh. Each edit is checked first, so the hotel never sells what it
/// cannot hand out, and refused with a reason when it would break something.
/// </summary>
public interface ICatalogEditService
{
    /// <summary>
    /// Edits saved since the last publish. A <c>:refresh catalog</c> puts them live too, without
    /// counting; a restart starts at none, the catalogs being loaded fresh.
    /// </summary>
    int UnpublishedChanges { get; }

    /// <summary>
    /// The steps since the last publish that can be undone, and those undone that can be done
    /// again. A restart or a publish starts it afresh.
    /// </summary>
    CatalogHistory History { get; }

    /// <summary>
    /// Runs <paramref name="edits"/> as one step of the history, named <paramref name="label"/>:
    /// a page built or many furni added is undone in one go, however many edits it took.
    /// </summary>
    Task<T> GroupAsync<T>(PlayerId editor, string label, Func<Task<T>> edits);

    /// <summary>
    /// Puts the newest step's rows back as they were before it, ids and order included; refused
    /// when one was changed since, or would take away what something now leans on.
    /// </summary>
    Task<CatalogEditResult> UndoAsync(PlayerId editor, CancellationToken ct);

    /// <summary>Does the step undone last again, as it left the rows.</summary>
    Task<CatalogEditResult> RedoAsync(PlayerId editor, CancellationToken ct);

    /// <summary>
    /// Undoes every step since the last publish, newest first, so the saved catalog is the one
    /// players have; stops at the first that can't be. Its id is how many steps were undone.
    /// They can be redone.
    /// </summary>
    Task<CatalogEditResult> DiscardAsync(PlayerId editor, CancellationToken ct);

    /// <summary>
    /// Makes and moves many pages and offers as one step, named <paramref name="label"/>: checked
    /// together first, so either all of it is saved or none of it and why.
    /// </summary>
    Task<CatalogTreeResult> BuildTreeAsync(
        PlayerId editor,
        string label,
        CatalogTreeDraft draft,
        CancellationToken ct
    );

    /// <summary>
    /// Why <see cref="BuildTreeAsync"/> would refuse this new page, or null; the checks that need
    /// no database, so a caller putting a tree together can leave out what would refuse all of it.
    /// </summary>
    string? CheckNewPage(CatalogPageDraft page);

    /// <summary>
    /// Why <see cref="BuildTreeAsync"/> would refuse this new offer, or null; the checks that need
    /// no database (what it gives, its name key, prices and club level), not its currency.
    /// </summary>
    string? CheckNewOffer(CatalogOfferDraft offer);

    /// <summary>
    /// Why <see cref="SaveFeaturedItemsAsync"/> would refuse these featured items, or null; the
    /// checks that need no database (how many there are, and each one's title, picture, what it
    /// opens and its end), not whether an offer one opens is there.
    /// </summary>
    string? CheckFeaturedItems(IReadOnlyList<CatalogFeaturedItemDraft> items);

    Task<CatalogEditResult> CreatePageAsync(
        PlayerId editor,
        int parentId,
        CatalogPageDraft draft,
        CancellationToken ct
    );

    /// <summary>
    /// Makes the catalog's root, the page every tab is under: a hotel with an empty catalog has
    /// none, and no page can be added until it has. Refused when the catalog has one, or for a
    /// root that would not be in the normal catalog.
    /// </summary>
    Task<CatalogEditResult> CreateRootAsync(
        PlayerId editor,
        CatalogPageDraft draft,
        CancellationToken ct
    );

    Task<CatalogEditResult> UpdatePageAsync(
        PlayerId editor,
        int pageId,
        CatalogPageDraft draft,
        CancellationToken ct
    );

    /// <summary>Puts a page under <paramref name="parentId"/> at <paramref name="index"/> among its children.</summary>
    Task<CatalogEditResult> MovePageAsync(
        PlayerId editor,
        int pageId,
        int parentId,
        int index,
        CancellationToken ct
    );

    /// <summary>Deletes an empty page: one with no pages under it and no offers on it.</summary>
    Task<CatalogEditResult> DeletePageAsync(PlayerId editor, int pageId, CancellationToken ct);

    Task<CatalogEditResult> CreateOfferAsync(
        PlayerId editor,
        CatalogOfferDraft draft,
        CancellationToken ct
    );

    Task<CatalogEditResult> UpdateOfferAsync(
        PlayerId editor,
        int offerId,
        CatalogOfferDraft draft,
        CancellationToken ct
    );

    /// <summary>
    /// Puts an offer on <paramref name="pageId"/> at <paramref name="index"/> among its offers,
    /// the same page to reorder it; both pages' offers are numbered afresh in their order.
    /// </summary>
    Task<CatalogEditResult> MoveOfferAsync(
        PlayerId editor,
        int offerId,
        int pageId,
        int index,
        CancellationToken ct
    );

    Task<CatalogEditResult> DeleteOfferAsync(PlayerId editor, int offerId, CancellationToken ct);

    /// <summary>
    /// Deletes many offers and pages as one edit, named <paramref name="label"/>: checked
    /// together first, so either all of them go or none, and why. An offer is refused for what
    /// <see cref="DeleteOfferAsync"/> refuses it for, and a page for an offer on it or a page
    /// under it that is not going too.
    /// </summary>
    Task<CatalogEditResult> DeleteManyAsync(
        PlayerId editor,
        string label,
        IReadOnlyCollection<int> offerIds,
        IReadOnlyCollection<int> pageIds,
        CancellationToken ct
    );

    /// <summary>
    /// Replaces the front page's featured items with these, placed in this order from 1.
    /// Saved with the id 0, there being no one row that was saved.
    /// </summary>
    Task<CatalogEditResult> SaveFeaturedItemsAsync(
        PlayerId editor,
        IReadOnlyList<CatalogFeaturedItemDraft> items,
        CancellationToken ct
    );

    /// <summary>
    /// Makes an offer of one floor or wall item a limited series, or changes its series. A new
    /// total moves what is left by as much, and is never below what is sold.
    /// </summary>
    Task<CatalogEditResult> SaveLimitedAsync(
        PlayerId editor,
        int offerId,
        CatalogLimitedDraft draft,
        CancellationToken ct
    );

    /// <summary>
    /// Takes the series off an offer: while none of it is sold or raffled, or, with
    /// <paramref name="withSales"/>, with the raffle's record of it - who entered, who won and
    /// the serial each was handed. The furni already handed out stays its owner's, stamped with
    /// its serial. Not undone with the editor's history.
    /// </summary>
    Task<CatalogEditResult> RemoveLimitedAsync(
        PlayerId editor,
        int offerId,
        bool withSales,
        CancellationToken ct
    );

    Task<CatalogPublishResult> PublishAsync(PlayerId editor, CancellationToken ct);

    /// <summary>The catalog's backups, the newest first.</summary>
    Task<IReadOnlyList<CatalogBackupSummary>> GetBackupsAsync(CancellationToken ct);

    /// <summary>A backup's rows as JSON, to download; null when it is gone.</summary>
    Task<CatalogBackupFile?> GetBackupFileAsync(int backupId, CancellationToken ct);

    /// <summary>
    /// Keeps a copy of the saved catalog - its pages, offers, products and featured items, as
    /// they are now, published or not - named <paramref name="name"/>, or after when it was
    /// taken when that is blank. <paramref name="automatic"/> marks one the hotel took itself,
    /// before a change that takes rows away, not one staff asked for. Its id is the backup's.
    /// </summary>
    Task<CatalogEditResult> BackupAsync(
        PlayerId editor,
        string? name,
        bool automatic,
        CancellationToken ct
    );

    /// <summary>
    /// Puts the saved catalog back as a backup has it, ids included, as one step that can be
    /// undone and goes live when published; the catalog it replaces is backed up first. Limited
    /// series stay as they are, and the rollback is refused, with why, when it would take away
    /// what one sells from, or names furniture or a currency that is gone.
    /// </summary>
    Task<CatalogEditResult> RollbackAsync(PlayerId editor, int backupId, CancellationToken ct);

    /// <summary>
    /// Puts the saved catalog back as a file sent from a computer has it, as
    /// <see cref="RollbackAsync"/> puts back a backup: a backup's downloaded file, JSON, gzipped
    /// or not. A column a row leaves out takes what a new row has, and featured items the file
    /// leaves out stay as they are. Refused, with why, when the file can't be read as a backup,
    /// or for what a rollback is. The id is the backup of what it replaced.
    /// </summary>
    Task<CatalogEditResult> RestoreFromFileAsync(
        PlayerId editor,
        string fileName,
        byte[] file,
        CancellationToken ct
    );

    /// <summary>
    /// Empties the saved catalog: every page but the root, and every offer, product and
    /// featured item, as one step that can be undone and goes live when published. The catalog
    /// is backed up before anything is taken away, so it can be rolled back to after a publish
    /// or a restart; the id is that backup's. A catalog that sells limited series is reset only
    /// <paramref name="withLimited"/>: then every series goes too, with its raffle entries and
    /// sales, as <see cref="RemoveLimitedAsync"/> takes one away, and that is not undone. The
    /// furni already handed out stays its owner's. Nothing changes when it is refused.
    /// </summary>
    Task<CatalogEditResult> ResetAsync(PlayerId editor, bool withLimited, CancellationToken ct);

    Task<CatalogEditResult> DeleteBackupAsync(PlayerId editor, int backupId, CancellationToken ct);
}
