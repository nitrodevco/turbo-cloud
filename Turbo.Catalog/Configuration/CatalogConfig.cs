namespace Turbo.Catalog.Configuration;

public class CatalogConfig
{
    public const string SECTION_NAME = "Turbo:Catalog";

    /// <summary>
    /// The longest text engraved on a trophy, in characters: one bought from the trophy page, and
    /// a mystery trophy engraved in a room.
    /// </summary>
    public int TrophyInscriptionMaxLength { get; init; } = 100;

    /// <summary>
    /// Configuration for LTD raffle weighting criteria.
    /// </summary>
    public LtdRaffleWeightConfig LtdRaffle { get; set; } = new();

    /// <summary>What the Builders Club allows and how often its borrow counts are recounted.</summary>
    public BuildersClubConfig BuildersClub { get; init; } = new();

    /// <summary>How many of an offer can be bought at once, and the bulk-buy bonus the client shows.</summary>
    public BundleDiscountConfig BundleDiscount { get; init; } = new();

    /// <summary>What a gift can be wrapped in, and what wrapping costs.</summary>
    public GiftWrappingConfig GiftWrapping { get; init; } = new();

    /// <summary>What the client is told about the marketplace (off until Turbo has one).</summary>
    public MarketplaceConfig Marketplace { get; init; } = new();

    /// <summary>The recycler: its slots, cost, cool down and prize table.</summary>
    public RecyclerConfig Recycler { get; init; } = new();

    /// <summary>The reception's promo articles and community goals.</summary>
    public ReceptionConfig Reception { get; init; } = new();

    /// <summary>How vouchers are redeemed and made.</summary>
    public VoucherConfig Vouchers { get; init; } = new();

    /// <summary>
    /// How long after an earning reaches the vault its holder is sent the vault's status unasked,
    /// in milliseconds; every earning in that time shares the one status. The official server's
    /// came 110-133 ms after the first notification of a burst.
    /// </summary>
    public int IncomeRewardStatusPushDelayMs { get; init; } = 100;
}
