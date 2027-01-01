using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// Habbo's catalogues to take in from a capture: <see cref="Capture"/> is what its client was
/// sent, the normal catalogue's index and pages, the Builders Club's, or both. A page the capture
/// has is added, or becomes what the capture has: its title, icon, layout, images and texts, and
/// its offers, those it does not list being removed. The pages here that it does not have stay as
/// they are, unless <see cref="RemoveUnknownPages"/> removes them from that catalogue, with their
/// offers. A page set safe from imports stays as it is either way. <see cref="Publish"/> puts it
/// in front of players once it is saved. <see cref="AddMissingCurrencies"/> adds the activity
/// points its offers are priced in that this hotel has no currency for, which takes
/// <c>content.manage</c>; without it those offers cost their credits only.
/// </summary>
public sealed record CatalogImportRequest(
    CatalogCapture? Capture,
    bool RemoveUnknownPages,
    bool Publish,
    bool AddMissingCurrencies = false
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

/// <summary>A node of the index: a page, or with page id -1 a heading that only leads to pages.</summary>
public sealed record CatalogCaptureNode(
    bool Visible,
    int Icon,
    int PageId,
    string? PageName,
    string? Localization,
    CatalogCaptureNode[]? Children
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
/// An offer as the page lists it. <see cref="Visible"/> is false for one the page hides, which is
/// hidden here too; a capture that does not say lists only what is shown.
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
    bool Visible = true
);

/// <summary>
/// A product as the page lists it, its class named as Habbo's furnidata has it.
/// <see cref="LimitedSize"/> is the series a limited edition is
/// one of, 0 for anything else. <see cref="SubscriptionDays"/> is how long a Habbo Club
/// membership (product type <c>h</c>) lasts, 0 for anything else.
/// </summary>
public sealed record CatalogCaptureProduct(
    string? ProductType,
    int SpriteId,
    string? ExtraParam,
    int Quantity,
    [property: JsonPropertyName("classname")] string? ClassName,
    int LimitedSize = 0,
    int SubscriptionDays = 0
);

/// <summary>
/// What taking a capture in does, or did, to each catalogue: null for one it had
/// nothing of. <see cref="Featured"/> is the front page's featured items as Habbo's replace them,
/// null when the capture has none (they are left as they are). <see cref="Currencies"/> are the
/// currencies added for its prices, none unless the import was asked to add them.
/// </summary>
public sealed record CatalogImportPlans(
    CatalogImportPlan? Normal,
    CatalogImportPlan? BuildersClub,
    CatalogImportFeatured? Featured,
    CatalogImportCurrency[] Currencies
)
{
    public bool Changes =>
        Normal?.Changes == true || BuildersClub?.Changes == true || Featured?.Changes == true;
}

/// <summary>
/// A currency this hotel lacks that <see cref="Offers"/> of the capture's offers are priced in:
/// the number the client knows it by, and the name it is added under.
/// </summary>
public sealed record CatalogImportCurrency(int ActivityPointType, string Name, int Offers);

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
/// <c>BUILDERS_CLUB</c>): the pages added, changed (what of them) and moved, those removed or
/// taken out of that catalogue (<see cref="PagesTakenOut"/>), the offers added, changed, moved
/// here from another of its pages and removed, and what was left out and why. Nothing to do is a
/// catalogue already in line with the capture. <see cref="OffersKept"/> are offers of its pages
/// that the capture does not list and that stay all the same. <see cref="Category"/> is the tab
/// the Builders Club's pages go under; the normal catalogue's tabs are its own.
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
    int OffersMoved,
    int OffersRemoved
)
{
    public bool Changes =>
        OffersAdded > 0
        || OffersChanged > 0
        || OffersMoved > 0
        || OffersRemoved > 0
        || PagesTakenOut.Length > 0
        || Pages.Any(x =>
            x.Action is not (CatalogImportPageChange.UNCHANGED or CatalogImportPageChange.SAFE)
        );
}

/// <summary>
/// One page of the capture and what happens to it: <c>add</c>, <c>update</c> (<see cref="Fields"/>
/// names what), <c>unchanged</c>, or for a page the capture does not have, <c>remove</c>, or
/// <c>out</c> when it only leaves this catalogue. <c>safe</c> is a page here set safe from
/// imports, left as it is whether the capture has it or not. <see cref="OffersMoved"/> are offers of another
/// page here moved onto it, and <see cref="OffersRemoved"/> those of its own that are deleted.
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
    int OffersMoved,
    int OffersRemoved
)
{
    public const string ADD = "add";
    public const string UPDATE = "update";
    public const string UNCHANGED = "unchanged";
    public const string OUT = "out";
    public const string REMOVE = "remove";
    public const string SAFE = "safe";
}

/// <summary>Part of the capture left out: a page (with how many offers it had) or an offer, and why.</summary>
public sealed record CatalogImportSkip(string What, string Reason, int Offers);
