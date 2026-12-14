using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// Habbo's catalogues to take in from a capture: <see cref="Capture"/> is what its client was
/// sent, the normal catalogue's index and pages, the Builders Club's, or both. Pages and offers
/// the capture has are added or brought in line with it, an offer it has on another page moved
/// there; nothing is deleted. The pages here that it does not have stay as they are, unless
/// <see cref="TakeOthersOut"/> takes them out of that catalogue. <see cref="Publish"/> puts it in
/// front of players once it is saved.
/// </summary>
public sealed record CatalogImportRequest(
    CatalogCapture? Capture,
    bool TakeOthersOut,
    bool Publish
);

/// <summary>
/// A capture of Habbo's catalogues: each one's index tree and the pages it was sent, by page id,
/// as its client reads them; either catalogue left out. <see cref="CapturedAtUtc"/> is when it
/// was made, which a featured item's end is counted from when the capture gives only the
/// seconds it had left.
/// </summary>
public sealed record CatalogCapture(
    CatalogCaptureIndex? BcIndex,
    Dictionary<string, CatalogCapturePageEntry>? BcPages,
    CatalogCaptureIndex? NormalIndex = null,
    Dictionary<string, CatalogCapturePageEntry>? NormalPages = null,
    DateTime? CapturedAtUtc = null
);

public sealed record CatalogCaptureIndex(CatalogCaptureNode? Root);

/// <summary>
/// A node of the index: a page, or with page id -1 a heading that only leads to pages.
/// <see cref="OfferIds"/> are the offers the client finds on it (by Habbo's ids), as it looks up
/// the page an offer is on.
/// </summary>
public sealed record CatalogCaptureNode(
    bool Visible,
    int Icon,
    int PageId,
    string? PageName,
    string? Localization,
    CatalogCaptureNode[]? Children,
    int[]? OfferIds = null
);

public sealed record CatalogCapturePageEntry(CatalogCapturePage? Page);

/// <summary>A page as its client was sent it, with the front page's featured items on the page that brought them.</summary>
public sealed record CatalogCapturePage(
    int PageId,
    string? Layout,
    CatalogCapturePageTexts? Localization,
    CatalogCaptureOffer[]? Offers,
    CatalogCaptureFrontPageItem[]? FrontPageItems = null
);

/// <summary>
/// A featured item of Habbo's front page, as the client reads it: <see cref="Type"/> 0 opens the
/// page named <see cref="CataloguePageLocation"/>, 1 the page Habbo's offer
/// <see cref="ProductOfferId"/> is on, 2 the product <see cref="ProductCode"/>.
/// <see cref="ExpirationSeconds"/> is what was left of it when the page was sent, 0 for never;
/// <see cref="ExpiresAtUtc"/> is that end as a time, when the capture says it.
/// </summary>
public sealed record CatalogCaptureFrontPageItem(
    int Position,
    string? ItemName,
    string? ItemPromoImage,
    int Type,
    string? CataloguePageLocation,
    int? ProductOfferId,
    string? ProductCode,
    int ExpirationSeconds,
    DateTime? ExpiresAtUtc = null
);

public sealed record CatalogCapturePageTexts(string[]? ImageDatas, string[]? TextDatas);

/// <summary>
/// An offer as the page lists it. <see cref="IsRent"/> and <see cref="CostSilver"/> are read
/// from a packet log; a JSON capture leaves them out.
/// </summary>
public sealed record CatalogCaptureOffer(
    int Id,
    string? LocalizationId,
    int CostCredits,
    int CostCurrency,
    int CostCurrencyType,
    bool CanGift,
    bool CanBundle,
    int ClubLevel,
    CatalogCaptureProduct[]? Products,
    bool IsRent = false,
    int CostSilver = 0
);

/// <summary>
/// A product as the page lists it: a JSON capture names its class as Habbo's furnidata has it,
/// a packet log only its sprite. <see cref="LimitedSize"/> is the series a limited edition is
/// one of, 0 for anything else.
/// </summary>
public sealed record CatalogCaptureProduct(
    string? ProductType,
    int SpriteId,
    string? ExtraParam,
    int Quantity,
    [property: JsonPropertyName("classname")] string? ClassName,
    int LimitedSize = 0
);

/// <summary>
/// The catalogue to take in from packet logs of Habbo's client: <see cref="NormalLog"/> the
/// normal catalogue's index and pages as it was sent them, <see cref="BuildersClubLog"/> the
/// Builders Club's, either one left out. Made together, the normal catalogue first, as one step.
/// A log does not say when its packets came, so <see cref="NormalLoggedAtUtc"/> (when the file
/// was last written) is what a featured item's end is counted from; without it, from now.
/// </summary>
public sealed record CatalogLogImportRequest(
    string? NormalLog,
    string? BuildersClubLog,
    bool TakeOthersOut,
    bool Publish,
    DateTime? NormalLoggedAtUtc = null
);

/// <summary>
/// What taking a capture or the logs in does, or did, to each catalogue: null for one it had
/// nothing of. <see cref="Featured"/> is the front page's featured items as Habbo's replace them,
/// null when the capture has none (they are left as they are).
/// </summary>
public sealed record CatalogImportPlans(
    CatalogImportPlan? Normal,
    CatalogImportPlan? BuildersClub,
    CatalogImportFeatured? Featured = null
)
{
    public bool Changes =>
        Normal?.Changes == true || BuildersClub?.Changes == true || Featured?.Changes == true;
}

/// <summary>
/// The featured items Habbo's front page has, as they replace this hotel's: each as it is saved
/// (an offer by this hotel's id, or by Habbo's while the import is still to make it), with what
/// was left out and why. <see cref="Changes"/> is whether they differ from the ones saved now.
/// </summary>
public sealed record CatalogImportFeatured(
    CatalogImportFeaturedItem[] Items,
    CatalogImportSkip[] Skipped,
    bool Changes
);

/// <summary>
/// A featured item to save: what it opens (<c>page</c>, <c>offer</c> or <c>product</c>, named by
/// <see cref="Value"/>) and when it comes off, null for never. <see cref="Note"/> says how a link
/// to one of Habbo's offers became this one, or is null.
/// </summary>
public sealed record CatalogImportFeaturedItem(
    int Position,
    string Title,
    string Image,
    string Type,
    string Value,
    DateTime? ExpiresAtUtc,
    string? Note
);

/// <summary>
/// What taking the capture in does, or did, to <see cref="Catalog"/> (<c>NORMAL</c> or
/// <c>BUILDERS_CLUB</c>): the pages added, changed (what of them), moved and taken out of that
/// catalogue, the offers added, changed and moved here from another of its pages, and what was
/// left out and why. Nothing to add, change, move or take out is a catalogue already in line
/// with the capture. <see cref="Category"/> is the tab the Builders Club's pages go under; the
/// normal catalogue's tabs are its own.
/// </summary>
public sealed record CatalogImportPlan(
    string Catalog,
    string Category,
    CatalogImportPageChange[] Pages,
    CatalogImportPageChange[] PagesTakenOut,
    int OffersAdded,
    int OffersChanged,
    int OffersKept,
    int OffersUnchanged,
    CatalogImportSkip[] Skipped,
    string[] MissingClasses,
    string[] Warnings,
    bool Saved,
    bool Published,
    int UnpublishedChanges,
    string[] MissingPictures,
    int OffersMoved
)
{
    public bool Changes =>
        OffersAdded > 0
        || OffersChanged > 0
        || OffersMoved > 0
        || PagesTakenOut.Length > 0
        || Pages.Any(x => x.Action != CatalogImportPageChange.UNCHANGED);
}

/// <summary>
/// One page of the capture and what happens to it: <c>add</c>, <c>update</c> (<see cref="Fields"/>
/// names what), <c>unchanged</c>, or <c>out</c> for a page taken out of the catalogue.
/// <see cref="OffersMoved"/> are offers of another page here moved onto it.
/// </summary>
public sealed record CatalogImportPageChange(
    string Name,
    string Title,
    string Path,
    string Action,
    int? PageId,
    string[] Fields,
    int OffersAdded,
    int OffersChanged,
    int OffersMoved
)
{
    public const string ADD = "add";
    public const string UPDATE = "update";
    public const string UNCHANGED = "unchanged";
    public const string OUT = "out";
}

/// <summary>Part of the capture left out: a page (with how many offers it had) or an offer, and why.</summary>
public sealed record CatalogImportSkip(string What, string Reason, int Offers);
